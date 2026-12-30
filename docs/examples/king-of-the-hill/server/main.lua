-- King of the hill: stand on the hill alone and you get a point every second. 60 points win. The hill moves every minute.
--
-- How to play: switch the mode on under pause > Mods. The host should be on foot, on dry and fairly flat ground.
--
-- Players without mods see the flag in the middle of the hill, the banners, and who is king (that player is tinted gold).
-- The edge of the hill can't be seen: it is 8 m around the flag.

modes.register{ id = "hill", name = "King of the hill", on_start = function()
  -- Made fresh each time the mode starts.
  local score = {}  -- points by player id
  local hill, flag  -- the area and the flag in its middle
  local king        -- the player who was alone on the hill a second ago

  local function move_hill()
    local host = players.all()[1]
    -- Free, level places near the host. nil (the host is seated, say) or an empty list means: try again later.
    local spots = host and host:free_spots(8)
    if not spots or #spots == 0 then return end
    local spot = spots[math.random(#spots)]

    if hill then hill:remove() end
    if flag then flag:remove() end

    local why
    hill, why = areas.circle(spot.x, spot.z, 8)
    if not hill then
      log.info("no hill: " .. why)
      return
    end
    flag, why = world.spawn("flag", spot.x, spot.y, spot.z, { fixed = true })
    if not flag then log.info("no flag: " .. why) end
    notify.banner(nil, "The hill moved!")
  end

  move_hill()
  timer.every(60, move_hill)

  timer.every(1, function()
    if not hill then
      move_hill() -- no place was found yet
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
    king:tint(1, 0.8, 0) -- red, green, blue from 0 to 1: gold
    if score[king.id] == 60 then notify.banner(nil, king.name .. " wins!") end
  end)
end }
