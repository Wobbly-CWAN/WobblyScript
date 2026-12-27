-- server/main.lua
-- Tag: one player glows green and is "it". Touch someone and they're "it" instead. After the round, whoever was free the
-- longest wins. The host simulates every player, so friends without mods can play.
local rules = require("shared/rules")

local TICK = 0.1
local DEAD_EVERY = 5              -- ticks between looks at who is dead
local HEAD_START = 5
local TAGGER_WAIT = 3             -- a new "it" can't tag for this long
local OLD_IT_SAFE = 5
local JOIN_SAFE = 5
local RESPAWN_SAFE = 3
local AWAY_DEAD = 15
local LONELY = 5                  -- seconds with fewer than 2 present before the round ends
local BREAK = 15
local BREAK_NOTICE = 10           -- "Next round in 10 seconds", this long before it
local GATHER_WAIT = 15
local OUTSIDE = 8
local MAX_RETURNS = 3
local OVER_AFTER = 30             -- play time from which "Tag is over" has the scores
local BANNER_GAP = 4
local SPOTS = 16
local GREEN = { 0.1, 1, 0.1 }
local NO_ROOM = "Tag: the host needs open ground around them to gather everyone"

-- ---- players

local function number(id) return tonumber(id) end

-- S.order holds everyone's id, lowest first, kept sorted as players come and go: sorting every tick costs too much.
local function add(S, h)
  local P = S.players[h.id]
  if P then return nil end
  P = { id = h.id, h = h, name = rules.clean(h.name or ""), score = 0, wait_until = 0, safe_until = 0, returns = 0 }
  S.players[h.id] = P
  local at = 1
  while S.order[at] and number(S.order[at]) < number(h.id) do at = at + 1 end
  table.insert(S.order, at, h.id)
  return P
end

local function remove(S, id)
  S.players[id] = nil
  S.its[id] = nil
  for i, other in ipairs(S.order) do
    if other == id then
      table.remove(S.order, i)
      break
    end
  end
end

-- The ids of "it", lowest first: a copy, safe to loop over while the roles change.
local function it_ids(S)
  local ids = {}
  for _, id in ipairs(S.order) do
    if S.its[id] then ids[#ids + 1] = id end
  end
  return ids
end

-- Present: in the session and not away. In play: present, with a position, not dead, and not sent back too often.
local function present(P) return P.valid and not P.away end
local function in_play(P) return present(P) and P.pos ~= nil and not P.dead and not P.out end

-- "Name (2)" for the second of two players in play with one name.
local function name_of(S, P)
  local before = 0
  for _, other in pairs(S.players) do
    if other ~= P and other.name == P.name and in_play(other) and number(other.id) < number(P.id) then before = before + 1 end
  end
  if before == 0 then return P.name end
  return P.name .. " (" .. (before + 1) .. ")"
end

-- Everyone's score under the name name_of gives them, in one pass: a full house would cost too much one by one.
local function scores_of(S)
  local scores, seen = {}, {}
  for _, id in ipairs(S.order) do
    local P = S.players[id]
    local before = seen[P.name] or 0
    local name = before == 0 and P.name or P.name .. " (" .. (before + 1) .. ")"
    if in_play(P) then seen[P.name] = before + 1 end
    scores[#scores + 1] = { id = number(id), name = name, score = P.score }
  end
  return scores
end

local function present_count(S)
  local n = 0
  for _, P in pairs(S.players) do
    if present(P) then n = n + 1 end
  end
  return n
end

local function in_play_ids(S)
  local ids = {}
  for _, id in ipairs(S.order) do
    if in_play(S.players[id]) then ids[#ids + 1] = id end
  end
  return ids
end

-- ---- banners

-- One banner shows every 4 s; returns when this one will, as far as this pack's own banners go.
local function say(S, key, text)
  local now = time.real()
  local at = S.due[key]
  if not at or at <= now then
    at = math.max(now, S.last_due + BANNER_GAP)
    S.due[key] = at
    S.last_due = at
  end
  notify.banner(nil, text, { replace = key })
  return at
end

local function it_names(S, bold)
  local names = {}
  for _, id in ipairs(it_ids(S)) do
    local name = name_of(S, S.players[id])
    if bold then name = "<b>" .. name .. "</b>" end
    names[#names + 1] = name
  end
  return rules.names(names), #names
end

local function say_it(S)
  local names, n = it_names(S, true)
  if n == 0 then return end
  say(S, "it", names .. (n == 1 and " is it!" or " are it!"))
end

-- ---- spots

-- The spot farthest, sideways, from the nearest "it"; the first one on a tie.
local function spot_for(S, P)
  local best, best_d = S.spots[1], -1
  for _, spot in ipairs(S.spots) do
    local nearest = math.huge
    for id in pairs(S.its) do
      local it = S.players[id]
      if it ~= P and it.pos then
        local dx, dz = spot.x - it.pos.x, spot.z - it.pos.z
        nearest = math.min(nearest, dx * dx + dz * dz)
      end
    end
    if nearest > best_d then best, best_d = spot, nearest end
  end
  return best
end

local function move(S, P, done)
  local spot = spot_for(S, P)
  return P.h:teleport(spot.x, spot.y, spot.z, done and { done = done } or nil)
end

-- ---- state

-- Position, death and being away, once a tick for everyone. Coming back from death is noted here.
local function look(S, now, every_dead)
  for _, id in ipairs(S.order) do
    local P = S.players[id]
    P.valid = P.h:valid()
    P.pos = nil
    if P.valid then
      local x, y, z = P.h:position()
      if x then P.pos = { x = x, y = y, z = z } end
      -- No position may be a death that isn't noted yet, or a new body that isn't there yet.
      if every_dead or not P.pos then
        local dead = P.h.is_dead == true
        if dead then
          P.dead = true
          P.dead_since = P.dead_since or now
        elseif P.dead and P.pos then
          P.dead = false
          P.dead_since = nil
          P.back = true
        end
      end
    end
    if P.dead then
      P.away = now - P.dead_since >= AWAY_DEAD
    else
      P.away = P.pos == nil
    end
  end
end

-- Who is back from death, and who joined mid-round and now has a body to move.
local function came_back(S, now)
  for _, id in ipairs(S.order) do
    local P = S.players[id]
    if P.joining and P.pos then
      P.joining = false
      if S.phase == "play" or S.phase == "gather" then
        P.safe_until = now + JOIN_SAFE
        if S.radius then move(S, P) end
      end
    end
    if P.back then
      P.back = false
      P.outside_since = nil
      if S.phase == "play" or S.phase == "gather" then
        if S.its[id] then
          P.wait_until = now + TAGGER_WAIT
        else
          P.safe_until = now + RESPAWN_SAFE
        end
        if S.radius then move(S, P) end
      end
    end
  end
end

-- ---- phases

local begin_round = nil

local function no_its(S)
  for _, id in ipairs(it_ids(S)) do S.players[id].h:tint(nil) end
  S.its = {}
end

local function back_in_play(S)
  for _, P in pairs(S.players) do P.out, P.outside_since, P.returns = false, nil, 0 end
end

local function wait_for_players(S)
  back_in_play(S)
  S.phase = "wait"
  S.spots = nil
  S.intro_due = true
  S.played = 0
  S.lonely_since = nil
  no_its(S)
  say(S, "clock", "Tag is waiting for another player")
end

local function make_it(S, P, now)
  S.its[P.id] = true
  P.wait_until = now + TAGGER_WAIT
  P.h:tint(GREEN[1], GREEN[2], GREEN[3])
end

local function drop_it(S, P)
  S.its[P.id] = nil
  P.h:tint(nil)
end

local function pick(S, ids)
  local i = math.random(#ids)
  local id = ids[i]
  table.remove(ids, i)
  return S.players[id]
end

local function start_round(S)
  local now = time.real()
  look(S, now, true)
  local runners = in_play_ids(S)
  if #runners < 2 then
    wait_for_players(S)
    return
  end
  S.phase = "play"
  S.ends = now + S.length
  S.played = 0
  S.lonely_since = nil
  S.said_minute, S.said_ten = false, false
  for _, P in pairs(S.players) do
    P.score, P.wait_until, P.safe_until = 0, 0, 0
  end
  S.its = {}
  S.wanted = rules.it_count(present_count(S))
  -- Not someone who was first "it" last round, while there's another choice.
  local fresh, again = {}, {}
  for _, id in ipairs(runners) do
    if S.last_first[id] then again[#again + 1] = id else fresh[#fresh + 1] = id end
  end
  local first = {}
  for _ = 1, math.min(S.wanted, #runners) do
    local P = pick(S, #fresh > 0 and fresh or again)
    make_it(S, P, now)
    first[P.id] = true
  end
  S.last_first = first
  local names, n = it_names(S, true)
  local shown = say(S, "it", names .. (n == 1 and " is it!" or " are it!") .. " 5 seconds to run")
  S.head_until = shown + HEAD_START
end

begin_round = function(S)
  local now = time.real()
  back_in_play(S)
  look(S, now, true)
  if #in_play_ids(S) < 2 then
    wait_for_players(S)
    return
  end
  S.length = tonumber(settings.get("minutes")) * 60
  local radius = tonumber(settings.get("area"))
  no_its(S)
  if S.intro_due then
    S.intro_due = false
    say(S, "clock", "Tag! Green is it. Don't let green touch you")
  end
  -- Gathering: right before the first round, and again after waiting for players.
  local pending = {}
  local asked = false
  if S.gather and not S.spots then
    local host = nil
    for _, P in pairs(S.players) do
      if P.h.is_host and P.valid then host = P end
    end
    local movers = {}
    for _, id in ipairs(in_play_ids(S)) do
      if not host or id ~= host.id then movers[#movers + 1] = S.players[id] end
    end
    local spots = host and host.h:free_spots(SPOTS)
    if spots and #spots >= #movers and #spots > 0 then
      S.spots = spots
      S.centre = host.pos
      for i, P in ipairs(movers) do
        local id = P.id
        pending[id] = true
        asked = true
        local spot = spots[i]
        if not P.h:teleport(spot.x, spot.y, spot.z, { done = function() pending[id] = nil end }) then pending[id] = nil end
      end
    elseif not S.warned then
      S.warned = true
      log.warn(NO_ROOM)
      say(S, "clock", NO_ROOM)
    end
  end
  S.radius = S.spots and radius or nil
  if asked and next(pending) then
    S.phase = "gather"
    S.pending = pending
    S.gather_until = now + GATHER_WAIT
  else
    start_round(S)
  end
end

local function end_round(S, now)
  local line = rules.score_line(rules.ranking(scores_of(S)))
  if line then say(S, "clock", line) end       -- before the colours go
  no_its(S)
  S.phase = "rest"
  S.rest_until = now + BREAK
  S.said_next = false
end

-- ---- play

-- Outside the play area for 8 s: back to a start spot, 3 times a round; after that out of play until back inside.
local function fence(S, P, now)
  local outside = false
  if S.radius and P.pos and not P.dead then
    local dx, dz = P.pos.x - S.centre.x, P.pos.z - S.centre.z
    outside = dx * dx + dz * dz > S.radius * S.radius
  end
  if not outside then
    P.outside_since = nil
    P.out = false
  elseif P.returns >= MAX_RETURNS then
    P.out = true
  else
    P.outside_since = P.outside_since or now
    if now - P.outside_since >= OUTSIDE then
      P.returns = P.returns + 1
      P.outside_since = nil
      move(S, P)
    end
  end
end

local function fill_its(S, now)
  local target = math.max(1, math.min(S.wanted, rules.it_count(present_count(S))))
  local count = #it_ids(S)
  local runners = {}
  for _, id in ipairs(in_play_ids(S)) do
    if not S.its[id] then runners[#runners + 1] = id end
  end
  local added = false
  while count < target and #runners > 0 do
    make_it(S, pick(S, runners), now)
    count = count + 1
    added = true
  end
  return added
end

local function touches(S, now)
  local changed = false
  if now < S.head_until then return changed end
  local playing = in_play_ids(S)
  -- A copy: a tag changes S.its, and the lowest id goes first.
  for _, id in ipairs(it_ids(S)) do
    local it = S.players[id]
    if S.its[id] and in_play(it) and now >= it.wait_until then
      local best, best_d = nil, nil
      local able = nil
      for _, other in ipairs(playing) do
        local P = S.players[other]
        if not S.its[other] and now >= P.safe_until then
          local dx, dy, dz = P.pos.x - it.pos.x, P.pos.y - it.pos.y, P.pos.z - it.pos.z
          local flat = dx * dx + dz * dz
          if flat <= 9.0 and math.abs(dy) <= 1.8 then
            if able == nil then
              able = it.h.is_seated ~= true and it.h.is_knocked_out ~= true and it.h.is_dead ~= true
            end
            local d = flat + dy * dy
            if able and (not best or d < best_d) and rules.touches(it.pos, P.pos, P.h.is_seated == true)
              and P.h.is_dead ~= true then
              best, best_d = P, d
            end
          end
        end
      end
      if best then
        make_it(S, best, now)
        drop_it(S, it)
        it.safe_until = now + OLD_IT_SAFE
        changed = true
      end
    end
  end
  return changed
end

local function play(S, now, dt)
  local changed = false
  for _, id in ipairs(S.order) do
    local P = S.players[id]
    if P.valid then fence(S, P, now) end
    if S.its[id] and P.valid and P.away then
      drop_it(S, P)
    elseif not S.its[id] and in_play(P) then
      P.score = P.score + dt
    end
  end
  S.played = S.played + dt
  if present_count(S) < 2 then
    S.lonely_since = S.lonely_since or now
    if now - S.lonely_since >= LONELY then
      wait_for_players(S)
      return
    end
  else
    S.lonely_since = nil
  end
  if fill_its(S, now) then changed = true end
  if touches(S, now) then changed = true end
  if changed then say_it(S) end

  local left = S.ends - now
  if left <= 0 then
    end_round(S, now)
    return
  end
  if left <= 60 and not S.said_minute then
    S.said_minute = true
    local names, n = it_names(S, false)
    if n > 0 then say(S, "it", "1 minute left. " .. names .. (n == 1 and " is it" or " are it")) end
  end
  if left <= 10 and not S.said_ten then
    S.said_ten = true
    say(S, "clock", "10 seconds!")
  end
end

local function tick(S)
  local now = time.real()
  local dt = math.min(now - S.last, 0.5)
  S.last = now
  S.ticks = S.ticks + 1
  look(S, now, S.ticks % DEAD_EVERY == 0)
  came_back(S, now)
  if S.phase == "gather" then
    local waiting = false
    for id in pairs(S.pending) do
      if S.players[id] then waiting = true end      -- who left counts as answered
    end
    if not waiting or now >= S.gather_until then start_round(S) end
  elseif S.phase == "wait" then
    if #in_play_ids(S) >= 2 then begin_round(S) end
  elseif S.phase == "play" then
    play(S, now, dt)
  elseif S.phase == "rest" then
    if now >= S.rest_until then
      begin_round(S)
    elseif not S.said_next and now >= S.rest_until - BREAK_NOTICE then
      S.said_next = true
      say(S, "clock", "Next round in 10 seconds")
    end
  end
end

-- ---- the mode

local current = nil

local function on_start()
  local S = {
    players = {}, order = {}, its = {}, last_first = {}, due = {}, last_due = -BANNER_GAP * 2, intro_due = true, gather = settings.get("gather"),
    phase = "wait", ticks = 0, last = time.real(), played = 0, wanted = 1, head_until = 0,
  }
  current = S
  for _, h in ipairs(players.all()) do add(S, h) end
  events.on("player_joined", function(h)
    local P = add(S, h)
    if not P then return end
    if S.phase == "play" or S.phase == "gather" then
      -- There may be no body yet: the move waits for one, and the protection starts again then.
      P.safe_until = time.real() + JOIN_SAFE
      P.joining = true
    end
  end)
  events.on("player_left", function(h) remove(S, h.id) end)
  begin_round(S)
  timer.every(TICK, function() tick(S) end)
end

-- One banner: a second one would be queued and dropped with the mode.
local function on_stop()
  local S = current
  current = nil
  local text = "Tag is over"
  if S and S.played >= OVER_AFTER then
    local scores = scores_of(S)
    if #scores > 0 then text = text .. ". " .. rules.standings(rules.ranking(scores)) end
  end
  notify.banner(nil, text, { replace = "clock" })
end

modes.register{ id = "tag", name = "Tag", on_start = on_start, on_stop = on_stop }
