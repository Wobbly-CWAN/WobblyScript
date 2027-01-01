### areas.circle(place: position, radius: number, options?: {height?: number}) -> area?, string?
- since: 1.2.0
- works for: everyone

Makes a round area around a place and returns it, or nil and why.

`place` is the middle of the circle. Without `height` the area reaches from far below to far above. With `height` it starts at the height of `place` and goes that far up.

An area is invisible. It only tells your script who and what is inside, so spawn something there if players should see where it is. An area made in a mode goes away when the mode ends.

An area counts a player by the middle of their body. To ask about the feet, use `area:contains(player.position)`.

A `radius` or `height` outside its limits is an error.

Limits: `radius` is 0.5 to 2,000 metres and `height` 0.5 to 4,000. 128 areas per pack, circles and boxes together.

Players without mods: they see nothing of the area itself, and it counts them like everyone else.

Why it can fail: `not the host`, `no position`, `position out of range`, `too many at once`, `the mode or script has ended`.

#### Example

```lua
local ring, why = areas.circle(position.new(300, 32, -11), 8)
if not ring then warn("no ring: " .. why) return end
players.banner("Players in the ring: " .. #ring:players())
```

### areas.box(place: position, width: number, height: number, depth: number) -> area?, string?
- since: 1.2.0
- works for: everyone

Makes a box-shaped area that stands on a place and returns it, or nil and why.

`place` is the middle of the floor of the box. The box reaches `height` metres up from there. If `place` has a direction, the box is turned that way: `depth` runs along the direction and `width` across it. Without one, `width` runs along x and `depth` along z.

In every other way it behaves like an area from `areas.circle`.

A size outside its limits is an error.

Limits: `width`, `height` and `depth` are each 0.5 to 4,000 metres. 128 areas per pack, circles and boxes together.

Players without mods: they see nothing of the area itself, and it counts them like everyone else.

Why it can fail: `not the host`, `no position`, `position out of range`, `too many at once`, `the mode or script has ended`.

#### Example

```lua
local room, why = areas.box(position.new(300, 32, -11, 45), 8, 4, 12)
if not room then warn("no room: " .. why) return end
players.banner("Players in the room: " .. #room:players())
```

### class area
- since: 1.2.0

A circle or a box in the world, made by `areas.circle` or `areas.box`.

An area prints as `area#<n>`, counted per pack, and `==` tells two areas apart. Methods are called with `:`. Reading a name that an area doesn't have is an error.

### area:contains(target: player | position | object) -> boolean
- since: 1.2.0
- works for: everyone

Whether this player, place or thing is inside the area right now.

A player counts by the middle of their body, a thing by one point, its `object.position`, and a position as it is. The answer is about this moment: a thing that a player holds counts too.

False for nil, for a dead player, one without a body or one who left, for a thing that isn't there, and after the area was removed.

Players without mods: it answers about them like about everyone else.

#### Example

```lua
local ring = areas.circle(position.new(300, 32, -11), 8)
for _, player in ipairs(players.all()) do
  if ring:contains(player) then player:banner("You're in the ring") end
end
```

### area:players() -> player[]
- since: 1.1.0
- works for: everyone

A list of the players inside the area right now, in the order of `players.all()`.

It is worked out when you call it. Dead players aren't in it, and a removed area has nobody.

Players without mods: they are in the list like everyone else.

#### Example

```lua
local ring = areas.circle(position.new(300, 32, -11), 8)
task.every(5, function()
  players.banner("Players in the ring: " .. #ring:players())
end)
```

### area:remove()
- since: 1.1.0
- works for: host

Removes the area, without any events.

Calling it again does nothing. An event that was already waiting when you removed the area still arrives.

#### Example

```lua
local ring = areas.circle(position.new(300, 32, -11), 8)
task.delay(30, function() ring:remove() end)
```

### area.is_valid -> boolean
- since: 1.2.0
- works for: host

False once the area was removed, or its mode or script ended.

#### Example

```lua
local ring = areas.circle(position.new(300, 32, -11), 8)
ring:remove()
print("still there:", ring.is_valid)
```

### event area.entered(player: player)
- since: 1.2.0
- works for: everyone

A player came into this area.

The host looks ten times a second. A player who is already inside when the area is made raises it on the first look, if you connect right away. A player is inside only with a body and while not dead.

A player who crossed the area between two looks raises `entered` and then `left`, so they may be out again while your function runs. A teleport or a respawn doesn't count as crossing. A pack with too much waiting misses events. `area:players()` is always right.

Players without mods: it works the same for them.

#### Example

```lua
local ring = areas.circle(players.all()[1].position, 10)
if not ring then return end
ring.entered:connect(function(player)
  player:banner("You're in the ring")
end)
```

### event area.left(player: player)
- since: 1.2.0
- works for: everyone

A player who was inside this area is no longer in it.

That happens when they go out, die inside it, or leave the game while inside. For a player who left the game, `id` and `name` still work. Removing the area raises nothing. A pack with too much waiting misses events.

Players without mods: it works the same for them.

#### Example

```lua
local ring = areas.circle(players.all()[1].position, 10)
if not ring then return end
ring.left:connect(function(player)
  players.banner(player.name .. " left the ring")
end)
```

### event area.object_entered(object: object, by?: player)
- since: 1.2.0
- works for: everyone

A prop or number board that your pack spawned has come into this area.

What counts is one point, the thing's `object.position`. For a ball that is its centre point. A ball that only touches the edge isn't inside yet, so make a goal a little deeper than it looks. A thing that a player holds isn't counted until they let go of it. Vehicles are never counted.

`by` is the player who held the thing within the last 10 seconds, for example to carry or throw it in. It is nil when nobody did, also for a ball that was only kicked or pushed.

Things that your pack didn't spawn raise nothing. A thing moved into the area with `object:teleport` does, and so does one spawned inside it. A thing that already lay there when you connected does not.

Players without mods: it works the same for what they throw, push or kick.

#### Example

```lua
local goal = areas.box(position.new(300, 32, -11), 7, 6, 6)
goal.object_entered:connect(function(object, by)
  players.banner((by and by.name or "Nobody") .. " scored!")
end)
local ball = world.spawn("football_large", position.new(300, 32, -30))
```

### event area.object_left(object: object)
- since: 1.2.0
- works for: everyone

A prop or number board that was inside this area has gone out of it.

It counts the same things as `area.object_entered`, by the same point. Picking a thing up inside the area changes nothing; it leaves when it is carried out. A thing that is removed or lost raises nothing here: `object.gone` tells you that.

Players without mods: it works the same for what they carry, push or kick out.

#### Example

```lua
local pen = areas.box(position.new(300, 32, -11), 7, 6, 6)
pen.object_left:connect(function(object)
  players.banner("The " .. object.kind .. " got out!")
end)
local ball = world.spawn("football_large", position.new(300, 32, -30))
```

### world.spawn(kind: string, place: position, options?: {anchored?: boolean, respawn?: boolean, done?: function(object: object, ok: boolean, why?: string)}) -> object?, string?
- since: 1.2.0
- works for: everyone
- needs: world.spawn

Puts a prop, vehicle or number board into the world and returns it as an object, or nil and why.

`kind` is a name from [Kinds you can spawn](spawn-ids.md), such as `"flag"`. A name that doesn't exist is an error that suggests the nearest one. `place` is a position; if it has a direction, the thing faces that way.

The thing appears a moment after the call. Until then `is_valid` is false. `done` runs once it is there, or with `false` and the reason when it didn't work.

- `anchored = true`: nobody can push it or carry it away. Vehicles can't be anchored.
- `respawn = true`: it comes back when the game takes it away. The game does that to things that no player is near. It waits while somebody stands on its place or that part of the map isn't loaded. You keep the same object. While it is away, `is_valid` is false and `position` is nil. It comes back where you spawned it, and `done` only reports that it arrived.

An anchored thing can still be taken away by the game, so a flag for a race needs both. What a mode spawned goes when the mode ends. `object:remove()` takes a thing away earlier.

Limits: 150 things per pack, at most 32 of them vehicles. For all packs together it is 300 and 48. 32 things at once, then 10 a second. A joined player's commands can have 8 things of a pack in the world.

Players without mods: they see the thing and can touch, carry and drive it like any other in the game.

Why it can fail: `not allowed`, `not the host`, `no position`, `position out of range`, `vehicles can't be anchored`, `too many at once`, `too soon`, `still busy, try again in a moment`, `not in this game version`, `not available right now`, `the mode or script has ended`. `done` can get `blocked` (something is in the way) or `the game didn't do it`.

#### Example

```lua
local flag, why = world.spawn("flag", position.new(300, 32, -11), { anchored = true, respawn = true })
if not flag then warn("no flag: " .. why) end
```

### world.objects() -> object[]
- since: 1.1.0
- works for: host

Lists the things your pack spawned that are in the world now, oldest first.

Another pack's things are never in it. A thing that is still on its way, or away until it comes back, isn't in it either.

#### Example

```lua
world.spawn("flag", position.new(300, 32, -11))
task.delay(2, function()
  for _, thing in ipairs(world.objects()) do print(thing.kind) end
end)
```

### world.kinds(filter?: string) -> {kind: string, is_vehicle: boolean, group: string, label: string}[]
- since: 1.2.0
- works for: host

Lists what can be spawned in this game version, sorted by kind.

`kind` is the name that `world.spawn` takes. `is_vehicle` is true for a vehicle. `group` and `label` describe it. With `filter`, you only get kinds whose name contains that text.

#### Example

```lua
for _, row in ipairs(world.kinds("ball")) do
  print(row.kind, row.label)
end
```

### world.hour -> number?
- since: 1.2.0
- works for: host

The hour of the game's day, from 0 up to 24, or nil where there's no clock.

6 is sunrise in the game's terms and 18 is evening. The clock goes on by itself.

#### Example

```lua
local hour = world.hour
if hour and hour >= 18 then print("it's evening") end
```

### world.weather -> string?
- since: 1.2.0
- works for: host

The name of the weather now, or nil where there's none to read.

The names are those of `world.weathers()`.

#### Example

```lua
local now = world.weather
print("weather now:", now or "none")
```

### world.set_hour(hour: number | nil, options?: {keep?: boolean}) -> boolean, string?
- since: 1.2.0
- works for: everyone
- needs: world.weather

Sets the hour of the game's day for everybody; returns true, or false and why.

`hour` is from 0 up to, not including, 24. Anything else is an error.

What a mode changes goes back by itself when the mode ends, unless the clock was changed by someone else since. `keep = true` leaves your hour in place. `world.set_hour(nil)` puts your mode's change back right away. Outside a mode nothing is put back. While a mode holds a change, the game saves the hour from before it.

Turning the clock back never starts a new day. A new day starts as it does in the game: when the clock passes midnight, by itself or because you set an hour from 0:00 to 6:00 while it was between 6:00 and midnight, or when everybody sleeps. A new day resets daily missions and completes "come back tomorrow" mission steps for everybody.

Players without mods: they see the new time of day.

Why it can fail: `not allowed`, `not the host`, `the mode or script has ended`, `not available right now`, `the game didn't do it` (the clock didn't take it, as when another mod holds the time).

#### Example

```lua
local ok, why = world.set_hour(20)
if not ok then warn("the hour stays: " .. why) end
```

### world.set_weather(id: string | nil, options?: {keep?: boolean}) -> boolean, string?
- since: 1.2.0
- works for: everyone
- needs: world.weather

Changes the weather for everybody; returns true, or false and why.

`id` is one of `world.weathers()`. A name that isn't there is an error that suggests the nearest one. The game goes on changing the weather by itself later.

What a mode changes goes back by itself when the mode ends, unless the weather was changed by someone else since. `keep = true` leaves your weather in place. `world.set_weather(nil)` puts your mode's change back right away. Outside a mode nothing is put back.

On PC Game Pass, a weather held by HostTools answers true and is put back within half a second.

Players without mods: they see the new weather.

Why it can fail: `not allowed`, `not the host`, `the mode or script has ended`, `not available right now`, `the game didn't do it` (another mod holds the weather).

#### Example

```lua
local ids = world.weathers()
local ok, why = world.set_weather(ids[1])
if not ok then warn("the weather stays: " .. why) end
```

### world.weathers() -> table
- since: 1.1.0
- works for: host

Lists the names of this game version's weathers, in the game's order.

The names come from the game, so look one up here instead of guessing it. The list is empty where there's no weather.

#### Example

```lua
for _, id in ipairs(world.weathers()) do
  print(id)
end
```

### world.is_cheats_on -> boolean
- since: 1.2.0
- works for: host

Whether cheats are on in the game right now.

Calls that change real money only work with cheats on.

#### Example

```lua
if not world.is_cheats_on then
  print("cheats are off, so this game pays no real money")
end
```

### world.map -> string
- since: 1.2.0
- works for: host

Which map is loaded: `island`, `space`, `arcade_lobby`, `arcade` or `other`.

It needs no permission and can be read at the top of the file.

#### Example

```lua
if world.map ~= "island" then
  print("this game is made for the island")
end
```

### class object
- since: 1.2.0

One thing that your pack spawned: a prop, a vehicle or a number board.

An object prints as `object#<n>`, counted per pack, and `==` tells two apart. Methods are called with `:`. Reading a name that an object doesn't have is an error.

### object.id -> string
- since: 1.2.0
- works for: host

A text that stands for this one thing, such as a key in a table.

No other thing gets the same one, also after `ws reload`. It means nothing after the game is restarted, so don't save it.

#### Example

```lua
local scores = {}
local flag = world.spawn("flag", position.new(300, 32, -11))
if flag then scores[flag.id] = 0 end
```

### object.number -> number
- since: 1.2.0
- works for: everyone
- set: everyone

The number that a number board shows.

Only the `number_board_...` kinds have one. Reading or setting it on anything else, or on a board that is gone, is an error. It starts at 0. Set a whole number; nil sets 0. A fraction or a text is an error.

Limits: a board shows -128 to 127. A number beyond that shows as the nearest end, the script still reads what it set, and the log says so once per line. The board changes at most 5 times a second and shows the newest number.

Players without mods: they see the number, also when they join later.

#### Example

```lua
local board = world.spawn("number_board_red", position.new(300, 32, -11))
if board then board.number = 3 end
```

### object.is_valid -> boolean
- since: 1.2.0
- works for: host

Whether the thing is in the world now.

False until it has arrived, while it is away before it comes back, and after it is gone.

#### Example

```lua
local flag = world.spawn("flag", position.new(300, 32, -11))
task.wait(2)
if flag and flag.is_valid then print("the flag is there") end
```

### object.position -> position?
- since: 1.2.0
- works for: host

Where the thing is now and which way it faces, or nil when it isn't valid.

It is a copy of that moment and doesn't move with the thing. For up to a tenth of a second after the game took a thing it is nil while `is_valid` still says true.

#### Example

```lua
local ball = world.spawn("beach_ball", position.new(300, 32, -11))
task.wait(2)
if ball and ball.position then print("the ball is at", ball.position) end
```

### object.kind -> string
- since: 1.1.0
- works for: host

What the thing is: the kind `world.spawn` made it from.

It stays readable after the thing is gone.

#### Example

```lua
local cart = world.spawn("golf_cart", position.new(300, 32, -11))
if cart then print("made a " .. cart.kind) end
```

### object.is_vehicle -> boolean
- since: 1.1.0
- works for: host

True for a vehicle, false for a prop or a number board.

It stays readable after the thing is gone.

#### Example

```lua
local cart = world.spawn("golf_cart", position.new(300, 32, -11))
if cart and cart.is_vehicle then print("you can drive it") end
```

### object:teleport(place: position) -> boolean, string?
- since: 1.2.0
- works for: everyone
- needs: world.spawn

Moves the thing to another place at once; returns true, or false and why.

If the position has a direction, the thing turns that way, otherwise it keeps its own. It doesn't pass through what lies between the two places, so an area on the way doesn't notice it. A vehicle is made anew at the new place: damage, a hitched trailer and what lay on it don't come along. A thing with `respawn = true` still comes back where you spawned it.

Limits: 16 moves a second per pack. Moving a vehicle counts as spawning one instead.

Players without mods: they see the thing at its new place.

Why it can fail: `not allowed`, `it's gone`, `still busy, try again in a moment`, `no position`, `position out of range`, `too soon`, `the mode or script has ended`, `blocked` (it stays where it was), `the game didn't do it`.

#### Example

```lua
local start = position.new(300, 32, -11)
local ball = world.spawn("football_large", start)
task.wait(2)
if ball and ball.is_valid then
  local ok, why = ball:teleport(start)
  if not ok then warn("the ball stays where it is: " .. why) end
end
```

### object:anchor() -> boolean, string?
- since: 1.2.0
- works for: everyone
- needs: world.spawn

Holds a prop where it is, so that it can't be pushed or dragged; returns true, or false and why.

It answers true when the prop is anchored already. A number board always stands where it is, so it answers true and nothing changes. Vehicles can't be anchored.

Players without mods: they can't move it either.

Why it can fail: `not allowed`, `it's gone`, `vehicles can't be anchored`, `still busy, try again in a moment`, `the game didn't do it`.

#### Example

```lua
local ball = world.spawn("beach_ball", position.new(300, 32, -11))
task.wait(2)
if ball and ball.is_valid then ball:anchor() end
```

### object:release() -> boolean, string?
- since: 1.2.0
- works for: everyone
- needs: world.spawn

Lets an anchored prop go, so that it can be pushed again; returns true, or false and why.

It answers true when the prop is loose already. A number board always stands where it is, so it answers true and nothing changes. Vehicles are never anchored.

Players without mods: they can push and carry it again.

Why it can fail: `not allowed`, `it's gone`, `vehicles can't be anchored`, `still busy, try again in a moment`, `the game didn't do it`.

#### Example

```lua
local flag = world.spawn("flag", position.new(300, 32, -11), { anchored = true })
task.wait(2)
if flag and flag.is_valid then flag:release() end
```

### object:remove()
- since: 1.2.0
- works for: everyone

Takes the thing out of the world.

It returns nothing and needs no permission. Calling it again does nothing. For your script the thing is gone at once. A vehicle that somebody sits in leaves the world once it is empty. A thing removed before it arrived never appears, and its `done` doesn't run.

Players without mods: the thing disappears for them too.

#### Example

```lua
local flag = world.spawn("flag", position.new(300, 32, -11))
task.delay(10, function()
  if flag then flag:remove() end
end)
```

### object:distance_to(target: position | player | object) -> number
- since: 1.2.0
- works for: host

How far the thing is from a position, player or object, in metres.

Height counts too. A player is measured from their feet. The answer is `math.huge` when one of the two has no place, for example a thing that is gone.

#### Example

```lua
local flag = world.spawn("flag", position.new(300, 32, -11))
task.wait(2)
for _, player in ipairs(players.all()) do
  if flag and flag:distance_to(player) < 5 then player:banner("You're at the flag") end
end
```

### event object.gone(why: string)
- since: 1.2.0
- works for: host

This thing is gone for good.

`why` is one of:

- `removed`: your script called `object:remove()`.
- `stopped`: the mode or script that spawned it ended. Only functions connected outside that mode or script hear it.
- `lost`: the game took it: its part of the map unloaded, it broke, it fell in water or a wand ate it.
- `replaced`: it was a vehicle of `player:drive`, and the player got another one or left the game.

A thing with `respawn = true` comes back instead of being `lost` or `replaced`, so only `removed` and `stopped` happen to it. A thing that never arrived raises nothing; `done` tells you that. The game is looked at ten times a second, so `lost` can be that late.

#### Example

```lua
local flag = world.spawn("flag", position.new(300, 32, -11))
if flag then
  flag.gone:connect(function(why) print("the flag is gone: " .. why) end)
  task.delay(5, function() flag:remove() end)
end
```

### position.new(x: number, y: number, z: number, yaw?: number) -> position
- since: 1.2.0
- works for: host

Makes a position: a place in the world, with or without a direction.

A position has the fields `.x`, `.y`, `.z` and `.yaw`. `x` and `z` run across the ground and `y` is the height, all in metres. `yaw` is the direction in degrees, clockwise seen from above: 0 faces towards growing `z`, 90 towards growing `x`. Without a direction, `.yaw` is nil.

A position can't be changed; make a new one. `==` compares the numbers and the direction. As table keys, two positions are two keys even when they are equal. `print` shows one as `(300.0, 32.0, -11.0)`.

Limits: a call that uses a place only takes one with `x`, `y` and `z` from -1,990 to 1,990, and otherwise answers `position out of range`.

#### Example

```lua
local spot = position.new(300, 32, -11, 90)
print(spot, spot.x, spot.y, spot.z, spot.yaw)
```

### position:offset(x: number, y: number, z: number) -> position
- since: 1.2.0
- works for: host

A new position moved by `x`, `y` and `z` metres along the world's axes.

The direction stays as it was, or stays missing. The old position doesn't change.

#### Example

```lua
local spot = position.new(300, 32, -11)
local above = spot:offset(0, 3, 0)
print(above)
```

### position:facing(yaw: number) -> position
- since: 1.2.0
- works for: host

The same place, facing the direction `yaw` in degrees.

#### Example

```lua
local spot = position.new(300, 32, -11)
local east = spot:facing(90)
print(east.yaw)
```

### position:forward(metres: number) -> position
- since: 1.2.0
- works for: host

The position that many metres ahead in the direction it faces.

The height and direction stay. A negative number goes back. A position without a direction is an error; use `position:facing` first.

#### Example

```lua
local spot = position.new(300, 32, -11, 90)
local ahead = spot:forward(5)
print(ahead)
```

### position:right(metres: number) -> position
- since: 1.2.0
- works for: host

The position that many metres to the right of the direction it faces.

The height and direction stay. A negative number goes left. A position without a direction is an error; use `position:facing` first.

#### Example

```lua
local spot = position.new(300, 32, -11, 0)
local beside = spot:right(2)
print(beside)
```

### position:distance_to(target: position | player | object) -> number
- since: 1.2.0
- works for: host

How far it is from here to a position, player or object, in metres.

Height counts too, the direction doesn't. A player is measured from their feet. The answer is `math.huge` when the target has no place.

#### Example

```lua
local spot = position.new(300, 32, -11)
for _, player in ipairs(players.all()) do
  print(player.name, spot:distance_to(player))
end
```

### color.rgb(r: number, g: number, b: number) -> color
- since: 1.2.0
- works for: host

Makes a color from its red, green and blue parts, each from 0 to 1.

A number outside 0 to 1 is an error. Divide a value up to 255 by 255. A color has the fields `.r`, `.g` and `.b`, also from 0 to 1. It can't be changed. `==` compares two colors, equal colors are the same table key, and `print` shows one as `#rrggbb`.

Twelve colors are ready to use: `color.red`, `color.orange`, `color.yellow`, `color.green`, `color.cyan`, `color.blue`, `color.purple`, `color.pink`, `color.brown`, `color.white`, `color.gray` and `color.black`.

#### Example

```lua
local violet = color.rgb(0.5, 0.2, 1)
print(violet, violet.r, violet.g, violet.b)
```

### color.from_string(text: string) -> color?, string?
- since: 1.2.0
- works for: host

Reads a color from a text that somebody typed, or returns nil and why.

The text is one of the twelve names of `color.rgb` (`grey` works too) or six hex digits such as `#ff8800`, with or without `#`. Capital letters and spaces around the text don't matter. Anything that isn't a text is an error.

Why it can fail: `not a color name or #rrggbb`.

#### Example

```lua
local chosen, why = color.from_string("orange")
if chosen then print(chosen) else warn(why) end
```

### color.text(color: color, text: string | number) -> string
- since: 1.2.0
- works for: host

The text marked so that banners and status lines show it in that color.

The characters `<` and `>` are taken out of `text`. The result is a text, so you can join it with other texts.

#### Example

```lua
local winner = color.text(color.green, "Green team")
players.banner(winner .. " wins!")
```

### storage.get(name: string, default?: any) -> any
- since: 1.2.0
- works for: host

Reads a value your pack saved in this world, or `default` when there is none.

Without `default`, a missing value is nil. A table comes back as a fresh copy, so changing it saves nothing until you call `storage.set`.

Saved values belong to one pack and one world save. The island and Space of a save share them. At the start, your script waits up to 5 seconds for them to load.

Limits: a name is 1 to 100 characters.

#### Example

```lua
local rounds = storage.get("rounds", 0)
print("rounds played:", rounds)
```

### storage.set(name: string, value: any) -> boolean, string?
- since: 1.2.0
- works for: host

Saves a value under a name; returns true, or false and why.

A value is a boolean, a number, a text, a color, a position, or a table of these. Players, objects and functions are an error, and so is nil: use `storage.remove`. Changes are written to disk shortly after, and when the pack stops.

Limits: a name is 1 to 100 characters. One value is at most 256 KB as it is written. All that a pack saves in a world, players included, is at most 8 MB; the host is warned at 80 percent. Tables go at most 8 deep and hold at most 65,536 entries.

Why it can fail: `too much data`.

#### Example

```lua
local ok, why = storage.set("rounds", storage.get("rounds", 0) + 1)
if not ok then warn("not saved: " .. why) end
```

### storage.remove(name: string) -> boolean
- since: 1.2.0
- works for: host

Removes a saved value; true when there was one.

#### Example

```lua
storage.set("winner", "Sam")
print(storage.remove("winner"))
```

### storage.is_saved -> boolean
- since: 1.2.0
- works for: host

Whether what you set is written to disk with the world.

False where there's no world save, as in the arcade, and when the saved file can't be read or was made by a newer WobblyScript. `storage.get` and `storage.set` still work then, but the values only last while the pack runs. `ws reload` clears them too.

#### Example

```lua
if not storage.is_saved then
  players.banner("Scores aren't saved here")
end
```

### class event
- since: 1.2.0

Something that can happen, such as `players.joined` or `area.entered`.

You connect a function to it, and the function runs each time. Reading an event runs nothing.

### event:connect(fn: function(...: any)) -> connection
- since: 1.2.0
- works for: host

Runs `fn` every time the event happens, and returns the connection.

Pass the function itself, without `()`. What you connect inside a mode ends with the mode. Connecting to a player, area or object that is gone does nothing.

A function that fails 5 times in a row is stopped; the pack goes on. For events about a player, the errors are counted for each player, and it stops for that player only. When the 5 in a row involve 3 or more players, it stops for everyone.

Limits: 1,024 connections per pack. One more is an error.

#### Example

```lua
players.died:connect(function(player)
  players.banner(player.name .. " fell over")
end)
```

### event:once(fn: function(...: any)) -> connection
- since: 1.2.0
- works for: host

Runs `fn` the next time the event happens, and only that time.

It counts towards the same limit as `event:connect`.

#### Example

```lua
players.died:once(function(player)
  players.banner(player.name .. " was the first to fall")
end)
```

### class connection
- since: 1.2.0

A function that is connected to an event, as `event:connect` returns it.

### connection:disconnect()
- since: 1.2.0
- works for: host

Stops the connected function from hearing the event.

Calls that were waiting and hadn't started are dropped. Calling it again does nothing.

#### Example

```lua
local heard = players.died:connect(function(player)
  print(player.name .. " fell over")
end)
task.delay(60, function() heard:disconnect() end)
```
