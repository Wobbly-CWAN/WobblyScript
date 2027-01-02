#!/usr/bin/env python3
# Makes docs/spawn-ids.md from spawnables.tsv. Run it again whenever the TSV changes (gate ST1 compares the ids).
# Usage, from the repository's root: python3 -I tools/spawn-table/make_doc.py WobblyScript/Data/spawnables.tsv docs/spawn-ids.md
import sys
rows = [l.rstrip('\n').split('\t') for l in open(sys.argv[1], encoding='utf-8') if l.strip() and not l.startswith('#')]
out = ['# Kinds you can spawn', '',
       'The kinds `world.spawn` takes. `world.kinds()` lists those your game version has, and the host can type `ws spawnables` in the',
       "console for the same list. The names in the Label column are the game's own asset names, the same in every language.", '',
       '## Good to know', '',
       '- The five potions (`potion_speed` and the rest) and the two wands (`blue_wand`, `green_wand`) act on players.',
       "- `taxi` lets its driver start the game's taxi job from the seat.",
       "- The `number_board_...` kinds show a number: set the spawned board's `number` to a whole number.",
       '- `garbage_truck` may be picked up by a running garbage job.',
       '- `ice_cream_truck` sells ice creams: a player who buys one pays for it.',
       '- Vehicles can\'t be anchored.',
       '- `hard_hat_fence` and `building_fence_with_sign` are 6.4 m wide, 4.3 m high and 0.34 m thick, and their position is the bottom middle. They are thin, so do not count on them to stop a fast car. Vanilla players (vanilla, the game without mods) see them too. Not tried in a game.',
       '- `game_2` is a small cassette, 0.385 x 0.068 x 0.437 m, and its position is the middle of its underside.',
       '- `rocket_bike` is missing from the older game version 0.9.6.5, where `world.spawn` answers `not in this game version`.',
       '- What a spawned thing makes by itself isn\'t your pack\'s: spells from `spell_book` and ice creams from `ice_cream_truck` aren\'t counted and aren\'t removed with it.',
       '- Money, things that unlock something or write to a player\'s save, and things a mission or a job asks for are left out.']
for group in sorted({r[2] for r in rows}):
    out += ['', '## ' + group.capitalize(), '', '| Kind | Prop, vehicle or board | Group | Label |', '|---|---|---|---|']
    out += ['| `%s` | %s | %s | %s |' % (r[0], r[1], r[2], r[4]) for r in sorted(rows) if r[2] == group]
open(sys.argv[2], 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
