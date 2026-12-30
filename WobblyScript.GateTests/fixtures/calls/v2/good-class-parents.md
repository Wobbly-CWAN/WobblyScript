# Script calls: Test Mod 1.2.0

## test.thing 1

### class test.thing.item
- since: 1.2.0

Any item.

### test.thing.item.name -> string
- since: 1.2.0
- works for: everyone

Its name.

### class test.thing.button : test.thing.item
- since: 1.2.0

A button.

### class test.thing.lever : test.thing.item, test.thing.button
- since: 1.2.0

A lever.

### test.thing.lever.is_on -> boolean
- since: 1.2.0
- works for: everyone

Whether it is on.
