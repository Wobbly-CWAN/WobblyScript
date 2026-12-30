-- server/main.lua
-- Vote Kick: the players vote someone out, with the emote wheel or the console. Needs Host Tools. Every PC has one vote, and the host's
-- own players can't be voted out. A vote lives only as long as the game runs; nothing is saved and nobody is banned.
local rules = require("shared/rules")
local info = use("hosttools.info", 1)
local kick = use("hosttools.kick", 1)
local emotes = use("hosttools.emotes", 1)

local TICK = 0.5
local TALLY_GAP = 5           -- the tally is said this often while a vote runs
local VOTE_GAP = 30           -- between the end of one vote and the next
local STARTER_WAIT = 300      -- after your vote failed
local TARGET_WAIT = 600       -- after a vote against a PC failed
local DOWN_WINDOW = 6         -- two thumbs down within this time start a vote
local DOWN_REACH = 3
local MESSAGE = "The players here voted you out."
local SWITCHED_OFF = "The host switched vote kicks off."

local S = nil                 -- the add-on's state
local typed = {}              -- ids whose command reached the pack

local function everyone_hears(text) notify.banner(nil, text, { replace = "votekick" }) end

-- An answer for one player. A banner to one joined player isn't tested in the game yet, so nothing waits on it.
local function tell(player, text)
  log.info(player.name .. ": " .. text)
  notify.banner(player, text)
end

-- Both thumb keys, or nil when this game version doesn't give them.
local function thumbs()
  local up, down = emotes.thumbs_up(), emotes.thumbs_down()
  if up and down then return up, down end
  return nil
end

-- The players on that player's PC, the first player first.
local function pc_of(player) return info.same_pc(player) or { player } end

local function switched_off(err) return string.find(tostring(err), "took back", 1, true) ~= nil end

-- ---- starting

local function refusal(word, name)
  if word == "host" or word == "staff" then return "You can't vote out the host's players." end
  if word == "leaving" then return name .. " is already leaving." end
  if word == "not_host" or word == "not_custom_game" then return "Vote kicks work only in a hosted custom game." end
  if word == "rate" then return "Too many kicks lately. Try again in a few minutes." end
  return name .. " can't be voted out right now."
end

-- A guest may go alone when the host's setting says so; a PC's first player takes the whole PC along.
local function scope_for(target, pc)
  if pc[1].id == target.id then return "pc" end
  return settings.get("guest")
end

-- true and what would leave ("player" or "pc"), or false and what to tell the player who asked.
local function may_vote_out(target, scope)
  local called, ok, word = pcall(kick.can, target, scope)
  if not called then
    if switched_off(ok) then return false, SWITCHED_OFF end
    log.warn("can't ask about " .. target.name .. ": " .. tostring(ok))
    return false, refusal(nil, rules.clean(target.name))
  end
  if not ok then return false, refusal(word, rules.clean(target.name)) end
  return true, word
end

-- The PCs that vote: every PC but the target's, keyed by its first player. Without emotes, only PCs that can type.
local function electorate(target_pc, emoting)
  local out = {}
  for _, p in ipairs(target_pc) do out[p.id] = true end
  local pcs, of, count = {}, {}, 0
  for _, p in ipairs(players.all()) do
    if not out[p.id] and not of[p.id] then
      local together = pc_of(p)
      local key = together[1].id
      local ids, answers = {}, emoting
      for _, q in ipairs(together) do
        ids[#ids + 1] = q.id
        if q.is_local or typed[q.id] then answers = true end
      end
      if answers then
        pcs[key] = #ids
        count = count + 1
        for _, id in ipairs(ids) do of[id] = key end
      end
    end
  end
  return pcs, of, count
end

local function start(starter, target)
  local now = time.real()
  if S.vote then return tell(starter, "A vote is already running.") end
  if now < S.next_vote then return tell(starter, "Wait " .. rules.minutes(S.next_vote - now) .. " before the next vote.") end
  local mine = S.starter_until[starter.id]
  if mine and now < mine then return tell(starter, "You started a vote a moment ago. Wait " .. rules.minutes(mine - now) .. ".") end
  if settings.get("starters") == "host" and not starter.is_host then return tell(starter, "Only the host can start a vote here.") end
  if starter.id == target.id then return tell(starter, "You can't vote yourself out.") end

  local target_pc = pc_of(target)
  local scope = scope_for(target, target_pc)
  local may, what = may_vote_out(target, scope)
  if not may then return tell(starter, what) end

  local smallest = tonumber(settings.get("min_players"))
  if #players.all() < smallest then return tell(starter, "A vote needs at least " .. smallest .. " players.") end

  local name = rules.clean(target.name)
  local number = info.pc(target)
  local spared = number and S.pc_until[number]
  if spared and now < spared then
    return tell(starter, "There was a vote against " .. name .. " a moment ago. Wait " .. rules.minutes(spared - now) .. ".")
  end

  local emoting = thumbs() ~= nil
  local leaving = {}
  if what == "pc" then
    for _, p in ipairs(target_pc) do leaving[#leaving + 1] = rules.clean(p.name) end
  else
    leaving[1] = name
  end
  local pcs, of, count = electorate(target_pc, emoting)
  if count == 0 then return tell(starter, "Nobody here can answer a vote.") end

  local seconds = tonumber(settings.get("seconds"))
  S.vote = {
    target = target, target_id = target.id, name = name, names = rules.names(leaving), count = #leaving, scope = scope,
    number = number, pcs = pcs, of = of, ballots = {}, ends = now + seconds, emotes = emoting,
    needed = settings.get("needed"), starter_id = starter.id, starter_name = rules.clean(starter.name),
    said_at = now,
  }
  log.info("vote against " .. target.name .. ", started by " .. starter.name)
  everyone_hears(rules.start_line(S.vote.names, seconds, emoting))
end

-- ---- answering and ending

local function ballot(player, yes)
  local V = S.vote
  local key = V.of[player.id]
  if not key then return false end
  V.ballots[key] = yes
  return true
end

local function counted(V)
  local yes, no, voters = 0, 0, 0
  for key in pairs(V.pcs) do
    voters = voters + 1
    if V.ballots[key] == true then yes = yes + 1 elseif V.ballots[key] == false then no = no + 1 end
  end
  return yes, no, voters
end

local function over(text)
  S.vote = nil
  S.next_vote = time.real() + VOTE_GAP
  everyone_hears(text)
end

-- After a vote that didn't pass: the starter and the PC voted on are left alone for a while.
local function waits(V)
  local now = time.real()
  S.starter_until[V.starter_id] = now + STARTER_WAIT
  if V.number then S.pc_until[V.number] = now + TARGET_WAIT end
end

local function failed(V, yes, need)
  waits(V)
  over(rules.failed_line(yes, need))
end

-- Only the ticker comes here. Inside a command the kick would act for whoever typed it, and Host Tools would refuse them.
local function passed(V, yes, no)
  local called, ok, word = pcall(kick.kick, V.target, {
    scope = V.scope,
    reason = "voted out, " .. yes .. " to " .. no .. ", started by " .. V.starter_name,
    message = MESSAGE,
  })
  if not called then
    if switched_off(ok) then return over(SWITCHED_OFF) end
    log.warn("the kick failed: " .. tostring(ok))
    return over(V.names .. " couldn't be voted out.")
  end
  if ok then return over(rules.passed_line(V.names, V.count, yes, no)) end
  log.warn("the kick was refused: " .. tostring(word))
  if word == "unavailable" then return over("This host can't remove a single guest.") end
  over(V.names .. " couldn't be voted out.")
end

local function tick()
  local V = S.vote
  if not V then return end
  local now = time.real()
  local yes, no, voters = counted(V)
  local need = rules.needed(voters, V.needed)
  local result = rules.result(yes, no, voters, need, now >= V.ends)
  if result == "pass" then return passed(V, yes, no) end
  if result == "fail" then return failed(V, yes, need) end
  if now - V.said_at >= TALLY_GAP then
    V.said_at = now
    everyone_hears(rules.tally_line(V.names, yes, no, need, math.ceil(V.ends - now), V.emotes))
  end
end

local function left(player)
  S.downs[player.id] = nil
  local V = S.vote
  if not V then return end
  if player.id == V.target_id then return over(V.name .. " left.") end
  local key = V.of[player.id]
  if not key then return end
  V.of[player.id] = nil
  V.pcs[key] = V.pcs[key] - 1
  if V.pcs[key] == 0 then
    V.pcs[key] = nil
    V.ballots[key] = nil
  end
end

-- ---- thumbs down twice next to someone

local function nearest(player)
  local x, y, z = player:position()
  if not x then return nil end
  local best, reach = nil, DOWN_REACH * DOWN_REACH
  for _, p in ipairs(players.all()) do
    if p.id ~= player.id then
      local a, b, c = p:position()
      if a then
        local d = (a - x) ^ 2 + (b - y) ^ 2 + (c - z) ^ 2
        if d <= reach then best, reach = p, d end
      end
    end
  end
  return best
end

local function thumbed_down(player)
  local other = nearest(player)
  local before = S.downs[player.id]
  S.downs[player.id] = nil
  if not other then return end
  local now = time.real()
  if before and before.id == other.id and now - before.at <= DOWN_WINDOW then return start(player, other) end
  S.downs[player.id] = { id = other.id, at = now }
  if not S.vote and may_vote_out(other, scope_for(other, pc_of(other))) then
    tell(player, "Thumbs down again to start a vote to kick " .. rules.clean(other.name) .. ".")
  end
end

local function emoted(player, key)
  local up, down = thumbs()
  if not up or (key ~= up and key ~= down) then return end
  if S.vote then
    ballot(player, key == up)
  elseif key == down and settings.get("starters") == "everyone" then
    thumbed_down(player)
  end
end

-- ---- commands

local function find(words)
  local wanted = table.concat(words, " ")
  local lower = string.lower(wanted)
  local found = {}
  for _, p in ipairs(players.all()) do
    if p.id == wanted then return p end
    if string.lower(p.name) == lower then found[#found + 1] = p end
  end
  if #found == 1 then return found[1] end
  if #found == 0 then return nil, "There is no player called " .. rules.clean(wanted) .. "." end
  local ids = {}
  for i, p in ipairs(found) do ids[i] = p.id end
  return nil, #found .. " players have that name. Use the number: " .. table.concat(ids, ", ") .. "."
end

local function answer(player, yes)
  typed[player.id] = true
  if not S then return end
  if not S.vote then return tell(player, "No vote is running.") end
  if not ballot(player, yes) then tell(player, "You have no vote in this one.") end
end

commands.register{
  name = "votekick",
  help = "Starts a vote to kick a player: cmd votekick <name>",
  who = "everyone",
  run = function(player, args)
    typed[player.id] = true
    if not S then return end
    if #args == 0 then return tell(player, "Type cmd votekick and the player's name.") end
    local target, why = find(args)
    if not target then return tell(player, why) end
    start(player, target)
  end,
}

commands.register{ name = "yes", help = "Votes yes in the running vote", who = "everyone", run = function(player) answer(player, true) end }
commands.register{ name = "no", help = "Votes no in the running vote", who = "everyone", run = function(player) answer(player, false) end }

commands.register{
  name = "votecancel",
  help = "Ends the running vote (host)",
  who = "host",
  run = function(player)
    if S and S.vote then
      waits(S.vote)       -- or starting and cancelling would fill the screen with banners
      return over("The host cancelled the vote.")
    end
    tell(player, "No vote is running.")
  end,
}

addons.register{
  id = "votekick",
  name = "Vote Kick",
  start = function()
    S = { next_vote = 0, starter_until = {}, pc_until = {}, downs = {} }
    events.on("hosttools.emotes.played", emoted)
    events.on("player_left", left)
    timer.every(TICK, tick)
  end,
}
