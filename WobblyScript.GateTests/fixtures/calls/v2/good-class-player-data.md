# Script calls: WobblyScript 1.2.0

Format: 2

## core 1

### class player
- since: 1.0.0

A player.

### player.data -> player_data
- since: 1.2.0
- works for: everyone

What is saved for this player.

### class player_data
- since: 1.2.0

Saved values of one player.

### player_data.is_saved -> boolean
- since: 1.2.0
- works for: everyone

Whether it is kept.

### player_data:get(key: string, fallback?: any) -> any
- since: 1.2.0
- works for: everyone

Reads a value.
