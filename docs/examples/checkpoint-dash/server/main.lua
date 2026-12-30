-- Checkpoint dash: a race, on foot or by car, through flags the host places.
--
-- How to play: walk the course and type `cmd gate` at each checkpoint, in order. Then switch the mode on under pause > Mods,
-- standing away from the first gate.
--
-- Players without mods see the flags and the banners, and are brought back to their last gate when they respawn. Only the
-- host needs mods; `cmd gate` is the host's alone.

-- One entry per gate: the area (which nobody can see), its place, and the flag that marks it.
local gates = {}
-- For each player id, the number of the next gate to reach. Nothing there means gate 1.
local at = {}

-- Puts a gate's flag into the world. It stands 2 m beside the gate's middle, because a thing can't be put down where a
-- player is standing, and the host stands right there when typing the command.
local function place_flag(gate)
  -- world.spawn gives back nil and a reason when it can't, so always check.
  local flag, why = world.spawn("flag", gate.x + 2, gate.y, gate.z, {
    fixed = true, -- it stays put and can't be knocked over
    done = function(flag, ok, why)
      -- The game answers a moment later. If it said no, forget the flag so it is tried again.
      if not ok and gate.flag == flag then
        gate.flag = nil
        log.info("no flag: " .. why)
      end
    end,
  })
  if not flag then log.info("no flag: " .. why) end
  gate.flag = flag
end

-- `cmd gate` adds a checkpoint where you stand.
commands.register{ name = "gate", help = "Adds a checkpoint where you stand", run = function(p)
  local x, y, z = p:position()
  if not x then return end -- no body right now
  local area, why = areas.circle(x, z, 5) -- 5 m around you
  if not area then
    log.info("no gate: " .. why)
    return
  end
  local gate = { area = area, x = x, y = y, z = z }
  gates[#gates + 1] = gate
  place_flag(gate)
  notify.banner(p, "Gate " .. #gates .. " added")
end }

-- An add-on runs for as long as the pack is on. This one looks after the flags, whether a race is on or not. (Events can
-- only be listened for from inside an add-on or a mode, not from the top of the file.)
addons.register{ id = "flags", name = "Gate flags", start = function()
  -- The game removes a fixed thing once every player is far from it. Remember that the flag is gone...
  events.on("object_gone", function(object, why)
    if why ~= "lost" then return end
    for _, gate in ipairs(gates) do
      if gate.flag == object then gate.flag = nil end
    end
  end)

  -- ...and put it back the next time someone walks into the gate.
  events.on("area_entered", function(area)
    for _, gate in ipairs(gates) do
      if gate.area == area and not gate.flag then place_flag(gate) end
    end
  end)
end }

modes.register{ id = "dash", name = "Checkpoint dash", on_start = function()
  at = {} -- everyone starts at gate 1
  if #gates == 0 then notify.banner(nil, "No gates yet: the host types cmd gate") end

  -- Handlers added here end when the mode is switched off.
  events.on("area_entered", function(area, p)
    local n = at[p.id] or 1
    local gate = gates[n]
    if not gate or area ~= gate.area then return end -- not the gate they need next
    at[p.id] = n + 1
    if n == #gates then
      local name = string.gsub(p.name, "[<>%c]", "") -- banners draw rich text
      notify.banner(nil, name .. " finished!") -- nil means everyone
    else
      notify.banner(p, "Checkpoint " .. n .. " of " .. #gates)
    end
  end)

  -- A player who died comes back somewhere else. Take them to the last gate they reached.
  events.on("player_respawned", function(p)
    local gate = gates[(at[p.id] or 1) - 1]
    if not gate then return end -- no gate reached yet
    local sent, why = p:teleport(gate.x, gate.y, gate.z, {
      done = function(p, ok, why)
        if not ok then log.info(p.name .. " wasn't moved: " .. why) end
      end,
    })
    if not sent then log.info(p.name .. " wasn't moved: " .. why) end
  end)
end }
