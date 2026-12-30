# Script calls: Test Mod 1.2.0

Format: 2

## test.thing 1

### class test.thing.light
- since: 1.2.0

A light.

### test.thing.light.is_on -> boolean
- since: 1.2.0
- works for: everyone
- needs: test.thing

Whether it is on.

### test.thing.light.color -> color
- since: 1.2.0
- works for: everyone
- set: modded-only
- needs: test.paint
- cheats: on

Its color.
