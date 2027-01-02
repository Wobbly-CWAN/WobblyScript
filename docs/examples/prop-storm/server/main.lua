-- Prop storm: while the weather is a storm, beach balls fall around every player and their cameras shake. Each ball is
-- swept up after 20 seconds.
--
-- This is not a mode: it runs for as long as the pack is on. It doesn't change the weather itself; wait for a
-- storm or make one (with another mod, or a pack of your own that calls world.set_weather).
--
-- Vanilla players (vanilla, the game without mods) see and can push the balls, and their cameras shake too. Only the
-- host needs mods.

-- Weather ids come from the game, so look for the word instead of guessing the whole id.
local function is_storm(id)
  if not id then return false end
  return id:find("storm") ~= nil or id:find("thunder") ~= nil
end

local function has_storm()
  for _, id in ipairs(world.weathers()) do
    if is_storm(id) then return true end
  end
  return false
end

-- Every 5 seconds, one ball for each player.
local function wave()
  if not is_storm(world.weather) then return end
  local balls = {}
  for _, player in ipairs(players.all()) do
    local position = player.position
    if position then
      -- world.spawn gives nil when it can't ("too many at once", "too soon"). That is fine here: no ball this time.
      local ball = world.spawn("beach_ball", position:offset(math.random(-6, 6), 13, math.random(-6, 6)))
      if ball then balls[#balls + 1] = ball end
      player:shake(0.5, 0.1) -- half a second, gently
    end
  end
  -- One timer for the wave, not one per ball: less to run.
  if #balls > 0 then
    task.delay(20, function()
      for _, ball in ipairs(balls) do ball:remove() end
    end)
  end
end

if has_storm() then
  task.every(5, wave)
else
  print("this game has no storm weather, so there is nothing to do")
end
