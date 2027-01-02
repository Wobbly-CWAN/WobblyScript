-- King of the hill: stand on the hill alone and you get a point every second. 60 points win. The hill moves every minute.
--
-- How to play: switch the mode on under pause > Mods. The host should be on foot, on dry and fairly flat ground.
--
-- Vanilla players (vanilla, the game without mods) see the flag in the middle of the hill, the banners, and who is king
-- (that player is tinted gold).
-- The edge of the hill can't be seen: it is 8 m around the flag.

local GOLD = color.rgb(1, 0.8, 0)

modes.register{ on_start = function()
  -- Made fresh each time the mode starts.
  local score = {}  -- points by player id
  local hill, flag  -- the area and the flag in its middle
  local king        -- the player who was alone on the hill a second ago

  -- True when the hill has a new place.
  local function move_hill()
    local host = players.all()[1]
    -- Free, level places near the host. nil (the host is seated, say) or an empty list means: try again later.
    local spots = host and host:free_spots(8)
    if not spots or #spots == 0 then return false end
    local spot = spots[math.random(#spots)]

    if hill then hill:remove() end
    if flag then flag:remove() end

    local why
    hill, why = areas.circle(spot, 8)
    if not hill then
      print("no hill: " .. why)
      return false
    end
    flag, why = world.spawn("flag", spot, { anchored = true })
    if not flag then print("no flag: " .. why) end
    return true
  end

  local function hill_moves()
    if move_hill() then players.banner("The hill moved!") end
  end

  hill_moves()
  task.every(60, hill_moves)

  task.every(1, function()
    if not hill then
      hill_moves() -- no place was found yet
      return
    end
    local on = hill:players()
    local alone = nil
    if #on == 1 then alone = on[1] end
    -- Take the colour off the last king only, not off everybody each second.
    if king and king ~= alone then king:tint(nil) end
    king = alone
    if not king then return end

    score[king.id] = (score[king.id] or 0) + 1
    king:tint(GOLD)
    if score[king.id] < 60 then return end

    -- A win ends the round: scores and the gold go, the hill moves and the next round starts at 0.
    local name = king.name
    score = {}
    king:tint(nil)
    king = nil
    -- One banner for both facts: "The hill moved!" again this soon would be refused as a duplicate.
    local news = move_hill() and " New round, the hill moved." or " New round."
    players.banner(name .. " wins!" .. news)
  end)
end }
