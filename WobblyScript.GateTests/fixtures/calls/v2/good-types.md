# Script calls: Test Mod 1.2.0

Format: 2

## test.thing 1

### class test.thing.item
- since: 1.2.0

Any item.

### test.thing.item.door -> test.thing.door?
- since: 1.2.0
- works for: everyone

Its door.

### class test.thing.door
- since: 1.2.0

A door.

### test.thing.find(part?: part<test.thing.item>, kind?: "red_door" | "blue-door" | names<test.thing.names>, near?: position, paint?: color | nil, done?: function(item: test.thing.item)) -> test.thing.item[] | nil, string?
- since: 1.2.0
- works for: everyone

Finds items.
