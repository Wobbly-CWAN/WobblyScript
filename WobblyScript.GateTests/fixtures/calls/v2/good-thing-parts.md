# Script calls: Test Mod 1.2.0

Format: 2

## test.thing 1

### class test.thing.item
- since: 1.2.0

Any item.

### test.thing.item.name -> string
- since: 1.2.0
- works for: everyone

Its name.

### test.thing.item.door -> test.thing.door?
- since: 1.2.0
- works for: everyone

Its door.

### test.thing.item.light -> test.thing.light?
- since: 1.2.0
- works for: everyone

Its light.

### class test.thing.door
- since: 1.2.0

A door.

### test.thing.door:open() -> boolean, string?
- since: 1.2.0
- works for: everyone

Opens it.

### event test.thing.door.opened(player: player?)
- since: 1.2.0
- works for: everyone

It opened.

### class test.thing.light
- since: 1.2.0

A light.

### test.thing.light.color -> color
- since: 1.2.0
- works for: everyone
- set: modded-only

Its color.
