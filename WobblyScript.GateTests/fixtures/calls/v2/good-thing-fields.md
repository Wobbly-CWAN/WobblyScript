# Script calls: Test Mod 1.2.0

Format: 2

## test.thing 1

### class test.thing.item
- since: 1.2.0

Any item.

### test.thing.item.light -> test.thing.light?
- since: 1.2.0
- works for: everyone

Lamps have it.

### test.thing.item.partner -> test.thing.item?
- since: 1.2.0
- works for: everyone

The item it is linked to.

### class test.thing.light
- since: 1.2.0

A light.

### test.thing.light.last -> test.thing.item?
- since: 1.2.0
- works for: everyone

The item it shone on last.
