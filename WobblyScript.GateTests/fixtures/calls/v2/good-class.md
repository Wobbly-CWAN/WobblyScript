# Script calls: Test Mod 1.2.0

Format: 2

## test.thing 1

### class test.thing.door
- since: 1.2.0

A door.

### test.thing.door.is_open -> boolean
- since: 1.2.0
- works for: everyone

Whether it is open.

### test.thing.door:open(speed?: number) -> boolean, string?
- since: 1.2.0
- works for: everyone

Opens it.

### event test.thing.door.opened(player: player?)
- since: 1.2.0
- works for: everyone

It opened.
