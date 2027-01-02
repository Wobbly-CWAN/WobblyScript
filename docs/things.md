# Things from other mods

A mod can add things of its own to WobblyScript, such as the lamps and gates of a map. A thing is made of parts: a lamp has a `light`, a gate has a `door` and a `button`. Each mod's page lists its things, their parts, and what vanilla players (vanilla, the game without mods) see of them.

A pack uses a mod's things through its module. List the module and its version number under `uses` in `wobblyscript.json`, then call `use` with the name. The examples here use a made-up module, `mymod.things`, with a lamp and a gate:

```lua
local things = use("mymod.things")

modes.register{ id = "round", on_start = function()
    local lamp = things.find("Stage lamp")
    local gate = things.find("Main gate")
    if not lamp or not gate then
        return false, "this map has no lamp and gate"
    end
    lamp.light.color = color.red
    gate.door:open()
end }
```

How you find a thing, and the names of its parts and calls, come from the mod. What follows is the same for every mod.

## What every thing has

| Name | What it is |
|---|---|
| `thing.is_valid` | `false` once the thing is gone |
| `thing.gone` | an event: it runs your function when the mod says the thing is gone, with the mod's reason |
| `thing.position` | where the thing is, or `nil` once it is gone. Only on things that have a place |
| `thing:distance_to(target)` | metres from the thing to a position, player, object or thing. Only on things that have a place |
| `part.thing` | the thing a part belongs to |
| `part.is_valid` | `false` once the thing is gone or has lost this part |

```lua
local things = use("mymod.things")

local lamp = things.find("Stage lamp")
if lamp then
    lamp.gone:connect(function(why)
        players.banner("The lamp is gone")
    end)
    print(lamp, lamp.is_valid, lamp.light.thing == lamp, lamp:distance_to(position.new(0, 0, 0)))
end
```

### Parts

- A thing has at most one part of a name.
- Asking for a part the thing doesn't have gives `nil`, so you can write `if thing.door then`.
- Using such a part is an error that names the thing and the parts it has.
- A misspelled name is an error too. It doesn't give `nil`.
- Once a thing is gone, reading its parts is an error. Check `is_valid` if you kept the thing for later.

### Setting and undoing

Some properties can be set, such as a light's colour. What a script sets goes back by itself when its mode or pack ends. If two packs set the same one, the newest shows. Setting it to `nil` takes your value back earlier.

Some actions need a permission that the host ticks. Without it, a method answers `false` and `not allowed`, and setting a property is an error.

### Events of parts

```lua
local things = use("mymod.things")

things.button.pressed:connect(function(thing, player)
    print(thing, "was pressed")
end)
```

`thing.button.pressed` is the event of one thing's button. `things.button.pressed` is the same event for every button the module has, and your function gets the thing first. Both take `:connect` and `:once`, as WobblyScript's own events do. Each mod's page says what its events pass and when there is no player.
