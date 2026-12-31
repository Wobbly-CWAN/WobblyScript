-- server/main.lua
-- Tag: one player glows green, plays without an outfit and is "it". Touch someone and they're "it" instead. After the round, whoever was free the
-- longest wins. The host simulates every player, so friends without mods can play.
local rules = require("shared/rules")

local TICK = 0.1
local DEAD_EVERY = 5              -- ticks between looks at who is dead
local HEAD_START = 5
local TAGGER_WAIT = 3             -- a new "it" can't tag for this long
local OLD_IT_SAFE = 5
local JOIN_SAFE = 5
local RESPAWN_SAFE = 3
local AWAY_DEAD = 15              -- also how long an "it" can stay out of play outside the area
local LONELY = 5                  -- seconds with fewer than 2 present before the round ends
local BREAK = 15
local BREAK_NOTICE = 10           -- "Next round in 10 seconds", this long before it
local GATHER_WAIT = 15
local OUTSIDE = 8
local MAX_RETURNS = 3
local MOVE_AGAIN = 0.5            -- a busy teleport is asked again this much later
local MOVE_TRIES = 5              -- asks in all
local OVER_AFTER = 30             -- play time from which "Tag is over" has the scores
local BANNER_GAP = 4
local SPOTS = 16
local GREEN = color.rgb(0.1, 1, 0.1)
local BUSY = "still busy, try again in a moment"   -- what a move answers while another one is under way
local NO_ROOM = "Tag: the host needs open ground around them to gather everyone"

-- ---- players

-- S.order holds everyone, lowest id first, kept sorted as players come and go: sorting every tick costs too much.
local function add(S, h)
  if S.players[h.id] then return nil end
  local P = { id = h.id, n = tonumber(h.id), h = h, name = rules.fit(h.name), score = 0, wait_until = 0, safe_until = 0, returns = 0 }
  S.players[P.id] = P
  local at = 1
  while S.order[at] and S.order[at].n < P.n do at = at + 1 end
  table.insert(S.order, at, P)
  return P
end

local function remove(S, id)
  local P = S.players[id]
  if not P then return end
  S.players[id] = nil
  P.it = false
  for i, other in ipairs(S.order) do
    if other == P then
      table.remove(S.order, i)
      break
    end
  end
end

-- Present: in the session and not away. In play: present, with a position, not dead, and not sent back too often.
local function present(P) return P.valid and not P.away end
local function in_play(P) return P.at ~= nil and not P.dead and not P.out end

-- "Name (2)" for the second of two players in play with one name.
local function name_of(S, P)
  local before = 0
  for _, other in ipairs(S.order) do
    if other == P then break end
    if other.name == P.name and in_play(other) then before = before + 1 end
  end
  return rules.numbered(P.name, before + 1)
end

-- Everyone's score under the name name_of gives them, in one pass: a full house would cost too much one by one.
local function scores_of(S)
  local scores, seen = {}, {}
  for _, P in ipairs(S.order) do
    local before = seen[P.name] or 0
    local name = rules.numbered(P.name, before + 1)
    if in_play(P) then seen[P.name] = before + 1 end
    scores[#scores + 1] = { id = P.n, name = name, score = P.score }
  end
  return scores
end

local function present_count(S)
  local n = 0
  for _, P in ipairs(S.order) do
    if present(P) then n = n + 1 end
  end
  return n
end

local function in_play_list(S)
  local list = {}
  for _, P in ipairs(S.order) do
    if in_play(P) then list[#list + 1] = P end
  end
  return list
end

-- ---- banners

-- When a banner under this key will show: one shows every 4 s, as far as this pack's own go, and a waiting one keeps its turn.
local function due(S, key)
  local now = time.now()
  local at = S.due[key]
  if at and at > now then return at end
  return math.max(now, S.last_due + BANNER_GAP)
end

local function say(S, key, text)
  local at = due(S, key)
  S.due[key] = at
  S.last_due = math.max(S.last_due, at)
  players.banner(text, { replace = key })
  return at
end

-- Whole seconds from when the next "clock" banner shows until a moment: a banner that has to wait says the time as it is then.
local function seconds_to(S, moment) return math.floor(moment - due(S, "clock") + 0.5) end

local function it_names(S, bold)
  local names = {}
  for _, P in ipairs(S.order) do
    if P.it then
      local name = name_of(S, P)
      if bold then name = "<b>" .. name .. "</b>" end
      names[#names + 1] = name
    end
  end
  return names
end

local function say_it(S)
  local names = it_names(S, true)
  if #names > 0 then say(S, "it", rules.it_line(names)) end
end

-- ---- spots

-- The spot farthest, sideways, from the nearest "it"; the first one on a tie. It's the same for every runner, so it's worked
-- out once a tick: a whole bus can be outside the area at once.
local function spot_for(S, P, now)
  if not P.it and S.far_at == now then return S.far end
  local its = {}
  for _, it in ipairs(S.order) do
    if it.it and it ~= P and it.at then its[#its + 1] = it.at end
  end
  local best, best_d = S.spots[1], -1
  for _, spot in ipairs(S.spots) do
    local nearest, x, z = math.huge, spot.x, spot.z
    for i = 1, #its do
      local dx, dz = x - its[i].x, z - its[i].z
      local d = dx * dx + dz * dz
      if d < nearest then nearest = d end
    end
    if nearest > best_d then best, best_d = spot, nearest end
  end
  if not P.it then S.far, S.far_at = best, now end
  return best
end

-- A busy teleport (another move of that player is still under way) is asked again from tick(), MOVE_TRIES times in all.
local function move(S, P, now, tries)
  tries = tries or 1
  P.again_at = nil
  local at = P.at
  if not at then return end        -- no body to move
  local function busy()
    if tries >= MOVE_TRIES then return end
    P.again_at, P.again_tries = time.now() + MOVE_AGAIN, tries + 1
    S.again = true
  end
  -- A free spot's yaw is 0: facing() leaves them looking where they were.
  local ok, why = P.h:teleport(spot_for(S, P, now):facing(at.yaw), { done = function(_, _, reason)
    if reason == BUSY then busy() end
  end })
  if why == BUSY then busy() end
end

-- Only while a round with a play area is on, and for a player who is here with a body.
local function move_again(S, now)
  S.again = false
  local playing = S.radius and (S.phase == "play" or S.phase == "gather")
  for _, P in ipairs(S.order) do
    local at = P.again_at
    if at then
      if not playing or P.dead or not P.at then
        P.again_at = nil
      elseif now >= at then
        move(S, P, now, P.again_tries)
      else
        S.again = true
      end
    end
  end
end

-- ---- state

-- Position, death and being away, once a tick for everyone. Coming back from death is noted here.
local function look(S, now, every_dead)
  local order = S.order
  for i = 1, #order do
    local P = order[i]
    local h = P.h
    local at = h.position
    P.at = at
    P.valid = at ~= nil or h.is_valid
    -- No position may be a death that isn't noted yet, or a new body that isn't there yet.
    if every_dead or not at then
      if h.is_dead then
        P.dead = true
        P.dead_since = P.dead_since or now
      elseif P.dead and at then
        P.dead = false
        P.dead_since = nil
        P.back = true
        S.arrivals = true
      end
    end
    if P.dead then
      P.away = now - P.dead_since >= AWAY_DEAD
    else
      P.away = at == nil
    end
    if P.joining and at then S.arrivals = true end
  end
end

-- Who is back from death, and who joined and now has a body to move.
local function came_back(S, now)
  S.arrivals = false
  local playing = S.phase == "play" or S.phase == "gather"
  for _, P in ipairs(S.order) do
    if P.joining and P.at then
      P.joining = false
      if playing then
        P.safe_until = now + JOIN_SAFE
        if S.radius then move(S, P, now) end
      end
    end
    if P.back then
      P.back = false
      P.outside_since = nil
      if playing then
        if P.it then
          P.wait_until = now + TAGGER_WAIT
        else
          P.safe_until = now + RESPAWN_SAFE
        end
        if S.radius then move(S, P, now) end
      end
    end
  end
end

-- ---- phases

local bare = true          -- the host's "outfit" setting

local function make_it(P, now)
  P.it = true
  P.wait_until = now + TAGGER_WAIT
  P.h:tint(GREEN)
  if bare then P.h:hide_outfit() end
end

local function drop_it(P)
  P.it = false
  P.h:tint(nil)
  P.h:show_outfit()
end

local function no_its(S)
  for _, P in ipairs(S.order) do
    if P.it then drop_it(P) end
  end
end

local function back_in_play(S)
  for _, P in ipairs(S.order) do P.out, P.outside_since, P.returns = false, nil, 0 end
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

local function pick(list) return table.remove(list, math.random(#list)) end

local function start_round(S)
  local now = time.now()
  look(S, now, true)
  local runners = in_play_list(S)
  if #runners < 2 then
    wait_for_players(S)
    return
  end
  S.phase = "play"
  S.ends = now + S.length
  S.played = 0
  S.lonely_since = nil
  S.said_minute, S.said_ten = false, false
  for _, P in ipairs(S.order) do
    P.score, P.wait_until, P.safe_until = 0, 0, 0
  end
  S.wanted = rules.it_count(present_count(S))
  -- Not someone who was first "it" last round, while there's another choice.
  local fresh, again = {}, {}
  for _, P in ipairs(runners) do
    if S.last_first[P.id] then again[#again + 1] = P else fresh[#fresh + 1] = P end
  end
  local first = {}
  for _ = 1, math.min(S.wanted, #runners) do
    local P = pick(#fresh > 0 and fresh or again)
    make_it(P, now)
    first[P.id] = true
  end
  S.last_first = first
  local shown = say(S, "it", rules.it_line(it_names(S, true)) .. " 5 seconds to run")
  S.head_until = shown + HEAD_START
end

local function begin_round(S)
  local now = time.now()
  back_in_play(S)
  look(S, now, true)
  if #in_play_list(S) < 2 then
    wait_for_players(S)
    return
  end
  S.length = tonumber(settings.minutes) * 60
  local radius = tonumber(settings.area)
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
    for _, P in ipairs(S.order) do
      if P.h.is_host and P.valid then host = P end
    end
    local movers = {}
    for _, P in ipairs(in_play_list(S)) do
      if P ~= host then movers[#movers + 1] = P end
    end
    local spots = host and host.h:free_spots(SPOTS)
    if spots and #spots >= #movers and #spots > 0 then
      S.spots = spots
      S.centre = host.at
      for i, P in ipairs(movers) do
        local id = P.id
        pending[id] = true
        asked = true
        local spot = spots[i]:facing(P.at.yaw)
        if not P.h:teleport(spot, { done = function() pending[id] = nil end }) then pending[id] = nil end
      end
    elseif not S.warned then
      S.warned = true
      warn(NO_ROOM)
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
local function fence(S, P, now, outside)
  if not outside then
    P.outside_since = nil
    P.out = false
    return
  end
  P.outside_since = P.outside_since or now
  if P.returns >= MAX_RETURNS then
    P.out = true
  else
    if now - P.outside_since >= OUTSIDE then
      P.returns = P.returns + 1
      P.outside_since = nil
      move(S, P, now)
    end
  end
end

-- its and runners are who is in play, lowest id first. A runner who is tagged leaves the list, so one tick can't tag twice.
local function touches(now, its, runners)
  local changed = false
  for i = 1, #its do
    local it = its[i]
    if now >= it.wait_until then
      local best, best_d, able = nil, nil, nil
      for j = 1, #runners do
        local P = runners[j]
        -- The widest reach first: the rest is only asked about someone that close.
        if now >= P.safe_until and rules.touches(it.at, P.at, true) then
          if able == nil then able = not (it.h.is_seated or it.h.is_knocked_out or it.h.is_dead) end
          if not able then break end
          local d = it.at:distance_to(P.at)
          if (not best or d < best_d) and rules.touches(it.at, P.at, P.h.is_seated) and not P.h.is_dead then
            best, best_d = j, d
          end
        end
      end
      if best then
        make_it(table.remove(runners, best), now)
        drop_it(it)
        it.safe_until = now + OLD_IT_SAFE
        changed = true
      end
    end
  end
  return changed
end

-- One pass over everyone, then the roles: with 16 players a pass for each question costs too much.
local function play(S, now, dt)
  local order, radius = S.order, S.radius
  local here, green, its, runners = 0, 0, {}, {}
  for i = 1, #order do
    local P = order[i]
    local at = not P.dead and P.at
    if radius and P.valid then
      local outside = false
      if at then
        local dx, dz = at.x - S.centre.x, at.z - S.centre.z
        outside = dx * dx + dz * dz > radius * radius
      end
      if outside or P.outside_since or P.out then fence(S, P, now, outside) end
    end
    if P.valid and not P.away then here = here + 1 end
    -- Away, or out of play outside the area for as long: nobody could be tagged any more, so someone else takes over.
    if P.it and P.valid and (P.away or P.out and now - P.outside_since >= AWAY_DEAD) then drop_it(P) end
    if P.it then green = green + 1 end
    if at and not P.out then
      if P.it then
        its[#its + 1] = P
      else
        runners[#runners + 1] = P
        P.score = P.score + dt
      end
    end
  end
  S.played = S.played + dt
  if here < 2 then
    S.lonely_since = S.lonely_since or now
    if now - S.lonely_since >= LONELY then
      wait_for_players(S)
      return
    end
  else
    S.lonely_since = nil
  end

  local changed = false
  -- For who left, is away or is out: random runners, as many as the number of players asks for.
  local target = math.max(1, math.min(S.wanted, rules.it_count(here)))
  while green < target and #runners > 0 do
    make_it(pick(runners), now)
    green = green + 1
    changed = true
  end
  if now >= S.head_until and touches(now, its, runners) then changed = true end
  if changed then say_it(S) end

  local left = S.ends - now
  if left <= 0 then
    end_round(S, now)
    return
  end
  if left <= 60 and not S.said_minute then
    S.said_minute = true
    local names = it_names(S, false)
    if #names > 0 then say(S, "it", rules.minute_line(names)) end
  end
  if left <= 10 and not S.said_ten then
    S.said_ten = true
    local seconds = seconds_to(S, S.ends)
    if seconds >= 3 then say(S, "clock", seconds .. " seconds!") end
  end
end

local function tick(S)
  local now = time.now()
  local dt = math.min(now - S.last, 0.5)
  S.last = now
  S.ticks = S.ticks + 1
  look(S, now, S.ticks % DEAD_EVERY == 0)
  if S.arrivals then came_back(S, now) end
  if S.again then move_again(S, now) end
  if S.phase == "gather" then
    local waiting = false
    for id in pairs(S.pending) do
      if S.players[id] then waiting = true end      -- who left counts as answered
    end
    if not waiting or now >= S.gather_until then start_round(S) end
  elseif S.phase == "wait" then
    if #in_play_list(S) >= 2 then begin_round(S) end
  elseif S.phase == "play" then
    play(S, now, dt)
  elseif S.phase == "rest" then
    if now >= S.rest_until then
      begin_round(S)
    elseif not S.said_next and now >= S.rest_until - BREAK_NOTICE then
      S.said_next = true
      say(S, "clock", "Next round in " .. seconds_to(S, S.rest_until) .. " seconds")
    end
  end
end

-- ---- the mode

local current = nil

local function on_start()
  bare = settings.outfit
  local S = {
    players = {}, order = {}, last_first = {}, due = {}, last_due = -BANNER_GAP * 2, intro_due = true, gather = settings.gather,
    phase = "wait", ticks = 0, last = time.now(), played = 0, wanted = 1, head_until = 0,
  }
  current = S
  for _, h in ipairs(players.all()) do add(S, h) end
  -- This also runs for everyone who is here already: add() leaves those alone.
  players.joined:connect(function(h)
    local P = add(S, h)
    if not P then return end
    -- There may be no body yet, for longer than a break lasts: the move and the protection wait for one.
    P.safe_until = time.now() + JOIN_SAFE
    P.joining = true
  end)
  players.left:connect(function(h) remove(S, h.id) end)
  begin_round(S)
  task.every(TICK, function() tick(S) end)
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
  players.banner(text, { replace = "clock" })
end

modes.register{ on_start = on_start, on_stop = on_stop }
