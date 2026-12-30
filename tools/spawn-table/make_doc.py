#!/usr/bin/env python3
# Makes docs/spawn-ids.md from spawnables.tsv. Run it again whenever the TSV changes (gate ST1 compares the ids).
# Usage, from the repository's root: python3 -I tools/spawn-table/make_doc.py WobblyScript/Data/spawnables.tsv docs/spawn-ids.md
import sys
rows = [l.rstrip('\n').split('\t') for l in open(sys.argv[1], encoding='utf-8') if l.strip() and not l.startswith('#')]
out = ['# Spawn ids', '',
       'The ids `world.spawn` takes. `world.spawnables()` lists those your game version has. The names in the Label column are',
       "the game's own asset names, the same in every language.", '',
       '## Good to know', '',
       '- The ten potions (`potion_big_head` and the rest; `potion_sack` is not one) and the two wands (`blue_wand`, `green_wand`) act on players.',
       "- `taxi` lets its driver start the game's taxi job from the seat.",
       '- `resource_sack` is what the construction job takes.',
       '- `garbage_truck` may be picked up by a running garbage job.',
       '- `ice_cream_truck` sells ice creams: a player who buys one pays for it.',
       '- Money, and things that unlock something or write to a player\'s save, are left out.']
for group in sorted({r[2] for r in rows}):
    out += ['', '## ' + group.capitalize(), '', '| Id | Kind | Group | Label |', '|---|---|---|---|']
    out += ['| `%s` | %s | %s | %s |' % (r[0], r[1], r[2], r[4]) for r in sorted(rows) if r[2] == group]
open(sys.argv[2], 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
