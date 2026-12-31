-- Checkpoint dash: a race, on foot or by car, through flags the host places.
--
-- How to play: walk the course and type `cmd gate` at each checkpoint, in order. Then switch the mode on under pause > Mods,
-- standing away from the first gate.
--
-- Players without mods see the flags and the banners, and are brought back to their last gate when they respawn. Only the
-- host needs mods; `cmd gate` is the host's alone.

-- One entry per gate: its position and the flag that marks it.
local gates = {}
-- For each player id, the number of the next gate to reach. Nothing there means gate 1.
local at = {}
local racing = false

-- Puts a gate's flag into the world. It stands 2 m beside the gate's middle, because a thing can't be put down where a
-- player is standing, and the host stands right there when typing the command.
local function place_flag(gate)
  -- world.spawn gives back nil and a reason when it can't, so always check.
  local flag, why = world.spawn("flag", gate.position:offset(2, 0, 0), {
    anchored = true, -- it stays put and can't be knocked over
    done = function(flag, ok, why)
      -- The game answers a moment later. If it said no, forget the flag so it is tried again.
      if not ok and gate.flag == flag then
        gate.flag = nil
        print("no flag: " .. why)
      end
    end,
  })
  if not flag then return print("no flag: " .. why) end
  gate.flag = flag
  -- The game removes an anchored thing once every player is far from it. Forget it then, so it's put back.
  flag.gone:connect(function(why)
    if why == "lost" and gate.flag == flag then gate.flag = nil end
  end)
end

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
  local area, why = areas.circle(position, 5) -- 5 m around you
  if not area then return print("no gate: " .. why) end
  local gate, number = { position = position }, #gates + 1
  gates[number] = gate
  place_flag(gate)
  -- Nobody can see an area. This one puts a lost flag back and counts the racers.
  area.entered:connect(function(player)
    if not gate.flag then place_flag(gate) end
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
