---@meta
-- WobblyScript 1.3.0, made from docs/script-calls.md.

--- Writes a line to the game's log file on the host's PC.
---@param ... any
function print(...) end

--- Writes a warning line to the game's log file on the host's PC.
---@param ... any
function warn(...) end

--- Gives you the module another mod offers, or nil and why.
---@param name string
---@return table
---@return string? why
function use(name) end

--- Runs another file of your pack once and gives you what it returned.
---@param path string
---@return any
function require(path) end

---@class time_library
time = {}

--- Returns the time in seconds, which goes on while the game is paused.
---@return number
function time.now() end

---@class modes_library
---@field ended event.modes.ended A game mode has ended, or didn't start, whether the host or a script started it.
modes = {}

--- Gives a game mode of your manifest its functions: `on_start` when it begins, `on_stop` when it ends.
---@param def { on_start: (fun(options: { map?: string }): any?, any?), on_stop?: (fun(): any?, any?), id?: string }
function modes.register(def) end

--- Returns every game mode of the packs that run, as a new list sorted by name.
---@return table
function modes.all() end

--- Ends the game mode that runs and starts this one; returns true, or false and why.
---@param id string
---@param options? { map?: string }
---@return boolean
---@return string? why
function modes.start(id, options) end

--- Ends your pack's running game mode; returns true, or false and why.
---@param text? string
---@return boolean
---@return string? why
function modes.stop(text) end

---@class event.modes.ended: event
---@field connect fun(self: event.modes.ended, fn: (fun(mode: table, how: string, why?: string): any?, any?)): connection
---@field once fun(self: event.modes.ended, fn: (fun(mode: table, how: string, why?: string): any?, any?)): connection

---@class players_library
---@field joined event.players.joined A player has appeared in the world: everyone who is there already, and then each one who joins.
---@field left event.players.left A player has left the game.
---@field died event.players.died A player has died.
---@field respawned event.players.respawned A player has a new body: after they died, after a respawn from the menu, or when a door or a job moves them.
---@field seated event.players.seated A player has sat down, such as in a vehicle.
---@field unseated event.players.unseated A player has got up from their seat.
players = {}

--- Returns every player in the world, as a new list.
---@return player[]
function players.all() end

--- Returns the player with this id or name, or nil and why.
---@param id_or_name string
---@return player?
---@return string? why
function players.find(id_or_name) end

--- Shows the game's own banner to everyone; returns true, or false and why.
---@param text string
---@param options? { replace?: string }
---@return boolean
---@return string? why
function players.banner(text, options) end

--- Keeps a line of text on every player's screen, or takes it away with nil; returns true, or false and why.
---@param text string|nil
---@param options? { ends_at?: number, started_at?: number, details?: string, banner?: boolean }
---@return boolean
---@return string? why
function players.status(text, options) end

--- Moves everyone, or the players in `who`, to the places; returns true, or false and why.
---@param places position[]
---@param who? player[]
---@return boolean
---@return string? why
function players.teleport(places, who) end

---@class event.players.joined: event
---@field connect fun(self: event.players.joined, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.players.joined, fn: (fun(player: player): any?, any?)): connection

---@class event.players.left: event
---@field connect fun(self: event.players.left, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.players.left, fn: (fun(player: player): any?, any?)): connection

---@class event.players.died: event
---@field connect fun(self: event.players.died, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.players.died, fn: (fun(player: player): any?, any?)): connection

---@class event.players.respawned: event
---@field connect fun(self: event.players.respawned, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.players.respawned, fn: (fun(player: player): any?, any?)): connection

---@class event.players.seated: event
---@field connect fun(self: event.players.seated, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.players.seated, fn: (fun(player: player): any?, any?)): connection

---@class event.players.unseated: event
---@field connect fun(self: event.players.unseated, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.players.unseated, fn: (fun(player: player): any?, any?)): connection

--- One player in the world, from the time they appear until they leave.
---@class player
---@field id string The player's number in this game, as text. (read-only)
---@field name string The player's name. (read-only)
---@field is_host boolean True for the host's first player. (read-only)
---@field is_on_host_pc boolean True for a player who plays on the host's PC, split-screen players included. (read-only)
---@field is_valid boolean True while the player is in the world. (read-only)
---@field is_dead boolean? True while the player is dead; nil when the game can't say or they left. (read-only)
---@field is_knocked_out boolean? True while the player is knocked out; nil when the game can't say or they left. (read-only)
---@field is_seated boolean? True while the player sits, such as in a vehicle; nil when the game can't say or they left. (read-only)
---@field is_in_water boolean? True while the player is in water; nil when the game can't say or they left. (read-only)
---@field position position? Where the player's feet are and the way they face; nil when they have no body. (read-only)
---@field body_position position? Where the middle of the player's body is; nil when they have no body. (read-only)
---@field data player_data The values your pack keeps about this person. (read-only)
---@field died event.player.died This player has died.
---@field left event.player.left This player has left the game.
---@field respawned event.player.respawned This player has a new body: after they died, after a respawn from the menu, or when a door or a job moves them.
---@field seated event.player.seated This player has sat down.
---@field unseated event.player.unseated This player has got up from their seat.
local player = {}

--- Shows the game's own banner to this player; returns true, or false and why.
---@param text string
---@param options? { replace?: string }
---@return boolean
---@return string? why
function player:banner(text, options) end

--- Keeps a line of text on this player's screen, or takes it away with nil; returns true, or false and why.
---@param text string|nil
---@param options? { ends_at?: number, started_at?: number, details?: string, banner?: boolean }
---@return boolean
---@return string? why
function player:status(text, options) end

--- Moves the player's feet to that position; returns true, or false and why.
---@param place position
---@param options? { done?: (fun(player: player, ok: boolean, why?: string): any?, any?) }
---@return boolean
---@return string? why
function player:teleport(place, options) end

--- Gives the player a new body, at the position or where the game puts them; returns true, or false and why.
---@param place? position
---@param options? { done?: (fun(player: player, ok: boolean, why?: string): any?, any?) }
---@return boolean
---@return string? why
function player:respawn(place, options) end

--- Holds the player so that they can't walk off; returns true, or false and why.
---@param place? position
---@return boolean
---@return string? why
function player:anchor(place) end

--- Ends your pack's hold on the player; returns true, or false and why.
---@return boolean
---@return string? why
function player:release() end

--- Makes a vehicle and puts the player at its wheel; returns true, or false and why.
---@param kind string
---@param place? position
---@param options? { done?: (fun(player: player, ok: boolean, why?: string): any?, any?), keep_speed?: boolean }
---@return boolean
---@return string? why
function player:drive(kind, place, options) end

--- Changes where the player looks from; returns true, or false and why.
---@param mode string
---@param a? position|object|player
---@param b? position|object
---@return boolean
---@return string? why
function player:set_camera(mode, a, b) end

--- Returns a list of free positions near the player, or nil and why.
---@param count number
---@return table?
---@return string? why
function player:free_spots(count) end

--- Colours the player's body, or takes your colour away with nil; returns true, or false and why.
---@param color color|nil
---@return boolean
---@return string? why
function player:tint(color) end

--- Takes the player's clothes off for now; returns true, or false and why.
---@return boolean
---@return string? why
function player:hide_outfit() end

--- Gives the player their clothes back; returns true, or false and why.
---@return boolean
---@return string? why
function player:show_outfit() end

--- Hides a player's map and minimap icon, far-away picture and name; returns true, or false and why.
---@return boolean
---@return string? why
function player:hide_icon() end

--- Shows the player's icon, picture and name again; returns true, or false and why.
---@return boolean
---@return string? why
function player:show_icon() end

--- Shakes the player's camera for a moment; returns true, or false and why.
---@param seconds number
---@param strength number
---@return boolean
---@return string? why
function player:shake(seconds, strength) end

--- True only when the host has given this player that permission.
---@param name string
---@return boolean
function player:has_permission(name) end

--- Returns how far the player's feet are from the target, in metres.
---@param target position|player|object
---@return number
function player:distance_to(target) end

---@class event.player.died: event
---@field connect fun(self: event.player.died, fn: (fun(): any?, any?)): connection
---@field once fun(self: event.player.died, fn: (fun(): any?, any?)): connection

---@class event.player.left: event
---@field connect fun(self: event.player.left, fn: (fun(): any?, any?)): connection
---@field once fun(self: event.player.left, fn: (fun(): any?, any?)): connection

---@class event.player.respawned: event
---@field connect fun(self: event.player.respawned, fn: (fun(): any?, any?)): connection
---@field once fun(self: event.player.respawned, fn: (fun(): any?, any?)): connection

---@class event.player.seated: event
---@field connect fun(self: event.player.seated, fn: (fun(): any?, any?)): connection
---@field once fun(self: event.player.seated, fn: (fun(): any?, any?)): connection

---@class event.player.unseated: event
---@field connect fun(self: event.player.unseated, fn: (fun(): any?, any?)): connection
---@field once fun(self: event.player.unseated, fn: (fun(): any?, any?)): connection

--- The values your pack keeps about one person, saved with the world on the host's PC.
---@class player_data
---@field is_saved boolean True when this person's values are kept after the world is closed. (read-only)
local player_data = {}

--- Returns the value saved under `name`, or `default` when there is none.
---@param name string
---@param default? any
---@return any
function player_data:get(name, default) end

--- Saves a value under `name`; returns true, or false and why.
---@param name string
---@param value any
---@return boolean
---@return string? why
function player_data:set(name, value) end

--- Deletes the value under `name`; returns true if there was one.
---@param name string
---@return boolean
function player_data:remove(name) end

---@class areas_library
areas = {}

--- Makes a round area around a place and returns it, or nil and why.
---@param place position
---@param radius number
---@param options? { height?: number }
---@return area?
---@return string? why
function areas.circle(place, radius, options) end

--- Makes a box-shaped area that stands on a place and returns it, or nil and why.
---@param place position
---@param width number
---@param height number
---@param depth number
---@return area?
---@return string? why
function areas.box(place, width, height, depth) end

--- A circle or a box in the world, made by `areas.circle` or `areas.box`.
---@class area
---@field is_valid boolean False once the area was removed, or its mode or script ended. (read-only)
---@field entered event.area.entered A player came into this area.
---@field left event.area.left A player who was inside this area is no longer in it.
---@field object_entered event.area.object_entered A prop or number board that your pack spawned has come into this area.
---@field object_left event.area.object_left A prop or number board that was inside this area has gone out of it.
local area = {}

--- Whether this player, place or thing is inside the area right now.
---@param target player|position|object
---@return boolean
function area:contains(target) end

--- A list of the players inside the area right now, in the order of `players.all()`.
---@return player[]
function area:players() end

--- Removes the area, without any events.
function area:remove() end

---@class event.area.entered: event
---@field connect fun(self: event.area.entered, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.area.entered, fn: (fun(player: player): any?, any?)): connection

---@class event.area.left: event
---@field connect fun(self: event.area.left, fn: (fun(player: player): any?, any?)): connection
---@field once fun(self: event.area.left, fn: (fun(player: player): any?, any?)): connection

---@class event.area.object_entered: event
---@field connect fun(self: event.area.object_entered, fn: (fun(object: object, by?: player): any?, any?)): connection
---@field once fun(self: event.area.object_entered, fn: (fun(object: object, by?: player): any?, any?)): connection

---@class event.area.object_left: event
---@field connect fun(self: event.area.object_left, fn: (fun(object: object): any?, any?)): connection
---@field once fun(self: event.area.object_left, fn: (fun(object: object): any?, any?)): connection

---@class world_library
---@field light_columns_free number How many more light columns there can be now, for all mods together; never below 0. (read-only)
---@field hour number? The hour of the game's day, from 0 up to 24, or nil where there's no clock. (read-only)
---@field weather string? The name of the weather now, or nil where there's none to read. (read-only)
---@field is_cheats_on boolean Whether cheats are on in the game right now. (read-only)
---@field map string Which map is loaded: `island`, `space`, `arcade_lobby`, `arcade`, `empty` or `other`. (read-only)
world = {}

--- Puts a prop, vehicle or number board into the world and returns it as an object, or nil and why.
---@param kind string
---@param place position
---@param options? { anchored?: boolean, respawn?: boolean, done?: (fun(object: object, ok: boolean, why?: string): any?, any?) }
---@return object?
---@return string? why
function world.spawn(kind, place, options) end

--- Builds many props of one kind, without collision, that are handled as one thing; returns them, or nil and why.
---@param kind string
---@param places table
---@param options? { color?: color, done?: (fun(pieces: pieces, ok: boolean, why?: string): any?, any?) }
---@return pieces?
---@return string? why
function world.pieces(kind, places, options) end

--- Puts up one of the game's columns of light, with its foot at `place`, and returns it, or nil and why.
---@param place position
---@param options? { look?: string }
---@return light_column?
---@return string? why
function world.light_column(place, options) end

--- Lists the things your pack spawned that are in the world now, oldest first.
---@return object[]
function world.objects() end

--- Gives you the same place on the ground, or nil and why.
---@param place position
---@return position?
---@return string? why
function world.ground(place) end

--- Lists what can be spawned in this game version, sorted by kind.
---@param filter? string
---@return { kind: string, is_vehicle: boolean, group: string, label: string }[]
function world.kinds(filter) end

--- Sets the hour of the game's day for everybody; returns true, or false and why.
---@param hour number|nil
---@param options? { keep?: boolean }
---@return boolean
---@return string? why
function world.set_hour(hour, options) end

--- Changes the weather for everybody; returns true, or false and why.
---@param id string|nil
---@param options? { keep?: boolean }
---@return boolean
---@return string? why
function world.set_weather(id, options) end

--- Lists the names of this game version's weathers, in the game's order.
---@return table
function world.weathers() end

--- Turns the game's own traffic off or back on; returns true, or false and why.
---@param on boolean
---@return boolean
---@return string? why
function world.set_traffic(on) end

--- What one `world.pieces` call built.
---@class pieces
---@field places table Where the pieces belong; reading gives a copy, and setting moves, adds and removes only what differs.
---@field color color? The colour of the pieces, or nil if none was set; setting it paints them all.
---@field is_valid boolean True from the call until the pieces are removed, or their mode or script ends. (read-only)
local pieces = {}

--- Removes all the pieces, over a few frames.
function pieces:remove() end

--- One column of light, from `world.light_column`.
---@class light_column
---@field is_valid boolean True until the column is removed, its mode or script ends, or the game takes it away for good. (read-only)
local light_column = {}

--- Changes what the column looks like, for everybody or for one player; returns true, or false and why.
---@param look string|nil
---@param player? player
---@return boolean
---@return string? why
function light_column:set_look(look, player) end

--- Plays the checkpoint sound of the game's own races for that player; returns true, or false and why.
---@param player player
---@return boolean
---@return string? why
function light_column:ding(player) end

--- Takes the column down.
function light_column:remove() end

--- One thing that your pack spawned: a prop, a vehicle or a number board.
---@class object
---@field id string A text that stands for this one thing, such as a key in a table. (read-only)
---@field number number The number that a number board shows.
---@field is_valid boolean Whether the thing is in the world now. (read-only)
---@field position position? Where the thing is now and which way it faces, or nil when it isn't valid. (read-only)
---@field kind string What the thing is: the kind `world.spawn` made it from. (read-only)
---@field is_vehicle boolean True for a vehicle, false for a prop or a number board. (read-only)
---@field gone event.object.gone This thing is gone for good.
local object = {}

--- Moves the thing to another place at once; returns true, or false and why.
---@param place position
---@return boolean
---@return string? why
function object:teleport(place) end

--- Holds a prop where it is, so that it can't be pushed or dragged; returns true, or false and why.
---@return boolean
---@return string? why
function object:anchor() end

--- Lets an anchored prop go, so that it can be pushed again; returns true, or false and why.
---@return boolean
---@return string? why
function object:release() end

--- Takes the thing out of the world.
function object:remove() end

--- How far the thing is from a position, player or object, in metres.
---@param target position|player|object
---@return number
function object:distance_to(target) end

---@class event.object.gone: event
---@field connect fun(self: event.object.gone, fn: (fun(why: string): any?, any?)): connection
---@field once fun(self: event.object.gone, fn: (fun(why: string): any?, any?)): connection

---@class position_library
position = {}

--- Makes a position: a place in the world, with or without a direction.
---@param x number
---@param y number
---@param z number
---@param yaw? number
---@return position
function position.new(x, y, z, yaw) end

---@class position
---@field x number
---@field y number
---@field z number
---@field yaw number?
local position = {}

--- A new position moved by `x`, `y` and `z` metres along the world's axes.
---@param x number
---@param y number
---@param z number
---@return position
function position:offset(x, y, z) end

--- The same place, facing the direction `yaw` in degrees.
---@param yaw number
---@return position
function position:facing(yaw) end

--- The position that many metres ahead in the direction it faces.
---@param metres number
---@return position
function position:forward(metres) end

--- The position that many metres to the right of the direction it faces.
---@param metres number
---@return position
function position:right(metres) end

--- How far it is from here to a position, player or object, in metres.
---@param target position|player|object
---@return number
function position:distance_to(target) end

---@class color_library
---@field red color
---@field orange color
---@field yellow color
---@field green color
---@field cyan color
---@field blue color
---@field purple color
---@field pink color
---@field brown color
---@field white color
---@field gray color
---@field black color
color = {}

--- Makes a colour from its red, green and blue parts, each from 0 to 1.
---@param r number
---@param g number
---@param b number
---@return color
function color.rgb(r, g, b) end

--- Reads a colour from a text that somebody typed, or returns nil and why.
---@param text string
---@return color?
---@return string? why
function color.from_string(text) end

--- The text marked so that banners and status lines show it in that colour.
---@param color color
---@param text string|number
---@return string
function color.text(color, text) end

---@class task_library
task = {}

--- Runs a function of its own, which may pause with `task.wait`, and returns it as a task.
---@param fn (fun(): any?, any?)
---@return task
function task.spawn(fn) end

--- Runs `fn` once after that many seconds, and returns a task that you can cancel.
---@param seconds number
---@param fn (fun(): any?, any?)
---@return task
function task.delay(seconds, fn) end

--- Runs `fn` again and again, that many seconds apart, and returns a task that you can cancel.
---@param seconds number
---@param fn (fun(): any?, any?)
---@return task
function task.every(seconds, fn) end

--- Pauses your function for that many seconds.
---@param seconds? number
function task.wait(seconds) end

---@class task
local task = {}

--- Stops a task that `task.spawn`, `task.delay` or `task.every` gave you.
function task:cancel() end

---@class storage_library
---@field is_saved boolean Whether what you set is written to disk with the world. (read-only)
storage = {}

--- Reads a value your pack saved in this world, or `default` when there is none.
---@param name string
---@param default? any
---@return any
function storage.get(name, default) end

--- Saves a value under a name; returns true, or false and why.
---@param name string
---@param value any
---@return boolean
---@return string? why
function storage.set(name, value) end

--- Removes a saved value; true when there was one.
---@param name string
---@return boolean
function storage.remove(name) end

--- The host's value of your manifest's setting with this id.
---@type table<string, any>
settings = {}

---@class commands_library
commands = {}

--- Adds a console command, typed as `cmd <id> [words]`.
---@param def { id: string, help?: string, who?: string, mode?: string, run: (fun(player: player, args: string[]): any?, any?) }
function commands.register(def) end

--- Something that can happen, such as `players.joined` or `area.entered`.
---@class event
local event = {}

--- Runs `fn` every time the event happens, and returns the connection.
---@param fn (fun(...: any): any?, any?)
---@return connection
function event:connect(fn) end

--- Runs `fn` the next time the event happens, and only that time.
---@param fn (fun(...: any): any?, any?)
---@return connection
function event:once(fn) end

--- A function that is connected to an event, as `event:connect` returns it.
---@class connection
local connection = {}

--- Stops the connected function from hearing the event.
function connection:disconnect() end

---@class color
---@field r number
---@field g number
---@field b number
local color = {}
