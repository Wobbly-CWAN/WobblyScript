-- Checkpoint dash: a race, on foot or by car, through flags the host places.
--
-- How to play: walk the course and type `cmd gate` at each checkpoint, in order. Then switch the mode on under pause > Mods,
-- standing away from the first gate.
--
-- Vanilla players (vanilla, the game without mods) see the flags and the banners, and are brought back to their last
-- gate when they respawn. Only the host needs mods; `cmd gate` is the host's alone.

-- One entry per gate, with its position.
local gates = {}
-- For each player id, the number of the next gate to reach. Nothing there means gate 1.
local at = {}
local racing = false

local function reached(number, player)
  if number ~= (at[player.id] or 1) then return end -- not the gate they need next
  at[player.id] = number + 1
  if number == #gates then
    players.banner(player.name .. " finished!")
  else
    player:banner("Checkpoint " .. number .. " of " .. #gates)
  end
end

-- `cmd gate` adds a checkpoint where you stand.
commands.register{ id = "gate", help = "Adds a checkpoint where you stand", run = function(player)
  local position = player.position
  if not position then return end -- no body right now
  -- world.spawn and areas.circle give back nil and a reason when they can't, so always check.
  local area, why = areas.circle(position, 5) -- 5 m around you
  if not area then return print("no gate: " .. why) end
  local number = #gates + 1
  gates[number] = { position = position }
  -- Beside the middle, because nothing can appear where a player stands. The game removes things nobody is near;
  -- respawn brings the flag back.
  world.spawn("flag", position:offset(3, 0, 0), { anchored = true, respawn = true })
  -- Nobody can see an area. This one counts the racers.
  area.entered:connect(function(player)
    if racing then reached(number, player) end
  end)
  player:banner("Gate " .. number .. " added")
end }

modes.register{
  on_start = function()
    at, racing = {}, true -- everyone starts at gate 1
    if #gates == 0 then players.banner("No gates yet: the host types cmd gate") end

    -- A player who died comes back somewhere else. Take them to the last gate they reached. A connection made here ends
    -- when the mode is switched off.
    players.respawned:connect(function(player)
      local gate = gates[(at[player.id] or 1) - 1]
      if not gate then return end -- no gate reached yet
      local sent, why = player:teleport(gate.position, {
        done = function(player, ok, why)
          if not ok then print(player.name .. " wasn't moved: " .. why) end
        end,
      })
      if not sent then print(player.name .. " wasn't moved: " .. why) end
    end)
  end,
  on_stop = function() racing = false end,
}
