-- Prop storm: while the weather is a storm, beach balls fall around every player and their cameras shake. Each ball is
-- swept up after 20 seconds.
--
-- This is an add-on, not a mode: it runs for as long as the pack is on. It doesn't change the weather itself; wait for a
-- storm or make one (with another mod, or a pack of your own that calls world.set_weather).
--
-- Players without mods see and can push the balls, and their cameras shake too. Only the host needs mods.

-- Weather ids come from the game, so look for the word instead of guessing the whole id.
local function is_storm(id)
  if not id then return false end
  return id:find("storm") ~= nil or id:find("thunder") ~= nil
end

addons.register{ id = "storm", name = "Prop storm", start = function()
  local found = false
  for _, id in ipairs(world.weathers()) do
    if is_storm(id) then found = true end
  end
  if not found then
    log.info("this game has no storm weather, so there is nothing to do")
    return
  end

  -- Every 5 seconds, one ball for each player.
  timer.every(5, function()
    if not is_storm(world.weather()) then return end
    local wave = {}
    for _, p in ipairs(players.all()) do
      local x, y, z = p:position()
      if x then
        -- world.spawn gives nil when it can't ("too many", "too fast"). That is fine here: no ball this time.
        local ball = world.spawn("beach_ball", x + math.random(-6, 6), y + 12, z + math.random(-6, 6))
        if ball then wave[#wave + 1] = ball end
        p:shake(0.5, 0.1) -- half a second, gently
      end
    end
    -- One timer for the wave, not one per ball: a pack can have only 64 timers.
    if #wave > 0 then
      timer.after(20, function()
        for _, ball in ipairs(wave) do ball:remove() end
      end)
    end
  end)
end }
