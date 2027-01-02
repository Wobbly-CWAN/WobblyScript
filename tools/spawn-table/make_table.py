#!/usr/bin/env python3
# Makes spawnables.tsv from a catalog dump (dump_catalog.py). A dev tool: the committed TSV is the source of truth.
# Ids never change and rows are never removed, so give the previous TSV as the third argument.
# Usage: python3 -I make_table.py catalog-steam-1.2.json spawnables.tsv [previous spawnables.tsv]
import json, re, sys, collections
SUFFIX = 'SandboxMenuPropScriptableObject'
WORDS = {'baloon': 'balloon', 'sandwitch': 'sandwich', 'barrito': 'burrito', 'shipreck': 'shipwreck', 'trolly': 'trolley',
         'greeen': 'green', 'formular': 'formula', 'yaght': 'yacht', 'bumber': 'bumper', 'convertable': 'convertible',
         'tomatos': 'tomatoes', 'cauiflower': 'cauliflower_2'}
# Scripts that leave a thing out, on the root or a child: sold at a bank for money, unlocks something or writes a player's
# save (money, unlocks and saves stay out of core).
LEFT = {'MoneyBag': 'money bag', 'RocketCar': 'gives an unlock', 'IceCreamScoop': 'gives an unlock',
        'FishingRod': "fills the fishing book in players' saves", 'Wardrobe': "writes players' saves"}
SKIP = {'tnt_machine': 'spawns bombs and has no body the toolkit can hold',
        'falling_platform': 'no DynamicObject: the toolkit answers Failed',
        'jungle_cog': 'the same prefab as cog',
        'bowling_pin_set': 'only its pins have a body, not the set: the toolkit answers Failed',
        'chess_board': 'no prefab on Steam or Game Pass',
        'king_of_the_jungle': 'no prefab on Steam or Game Pass'}
# Things the game recognises by their prefab, read from the bundles of Steam 1.2: a copy would count in a mission or a job,
# or give a museum artifact. Listed by hand, so check a new game version's things before keeping them.
_HANDED_IN = 'a mission takes it as its delivery item'
_POTION = 'smashing it at its spot in the wizard area gives a museum artifact'
_VASE = 'can drop a money bag museum artifact when broken'
SKIP.update(dict.fromkeys(('alien_proof', 'bee_keeper_net', 'bottled_water', 'bouncy_ball_with_face', 'bread', 'cat_food', 'coffee',
                           'floor_torch', 'fries', 'golden_bowling_ball', 'icecream_tub', 'large_cake', 'sandwich', 'shopping_trolley'), _HANDED_IN))
SKIP.update(dict.fromkeys(('potion_big_head', 'potion_fly_away', 'potion_rainbow', 'potion_sleep', 'potion_small_head'), _POTION))
SKIP.update(dict.fromkeys(('breakable_vase_1', 'breakable_vase_2'), _VASE))
SKIP.update({'cog': "fills a cog slot in a mission", 'trial_hat': 'a mission takes it as the hat to hand in',
             'resource_sack': 'the construction job takes it as building material',
             'potion_sack': 'hands out potions and which ones is not checked'})
def ident(asset):
    s = asset[:-len(SUFFIX)] if asset.endswith(SUFFIX) else asset
    s = s.strip('_ ')
    head, _, rest = s.partition('_')
    if rest and head.lower() in ('prop', 'props', 'vehicle'): s = rest
    s = re.sub(r'([a-z])([A-Z0-9])', r'\1_\2', s)          # camelCase and a trailing number get their own word
    s = re.sub(r'([A-Z]+)([A-Z][a-z])', r'\1_\2', s)
    words = [WORDS.get(w, w) for w in re.sub(r'[^a-z0-9]+', '_', s.lower()).strip('_').split('_')]
    if len(words) > 1 and words[-1] == 'prop': words.pop()
    return '_'.join(words)
def label(asset):
    s = asset[:-len(SUFFIX)] if asset.endswith(SUFFIX) else asset
    s = s.strip('_ ')
    head, _, rest = s.partition('_')
    if rest and head.lower() in ('prop', 'props', 'vehicle'): s = rest
    return s.replace('_', ' ').strip()
rows = json.load(open(sys.argv[1]))
prev = {}
if len(sys.argv) > 3:
    for line in open(sys.argv[3]):
        if line.startswith('#') or not line.strip(): continue
        f = line.rstrip('\n').split('\t'); prev[f[3]] = f[0]          # guid -> id: an id never changes once released
out, left = [], []
for r in rows:
    name = ident(r['asset'])            # what the rules go by: a second asset of one prefab keeps its own name here
    why = SKIP.get(name) or next((why for script, why in LEFT.items() 
                                  if script in r.get('all_scripts', r.get('root_scripts', []))), None)
    i = name if why else prev.get(r['guid']) or name
    kind = 'vehicle' if r['spawner'] == 'VehicleSpawner' else 'prop'
    (left if why else out).append((i, kind, r['category'].lower(), r['guid'], label(r['asset']), why))
# Not in the Sandbox catalogue: the observatory's machines, which scripts use as number boards.
for colour, guid in (('blue', '849370c6112e3f74ea4abdbf0fc92c41'), ('green', '9f9dd798dadfe4042a6ddf74a3612fb3'),
                     ('red', '607113aeacdba7f41899470718bdb1b4'), ('yellow', 'fc57b4136d6afdb479587ecb25c853ad')):
    out.append(('number_board_' + colour, 'board', 'number boards', guid, 'Number board ' + colour, None))
# Not in the Sandbox catalogue either: two building site fences.
for fence, guid, shown in (('hard_hat_fence', '9b7c58e99dd111a4d8e6eccbfee11934', 'Hard Hat Fence'),
                           ('building_fence_with_sign', '556a6030a6d609d4fa8b40d7b38642c9', 'Building Fence with Sign')):
    out.append((fence, 'prop', 'construction', guid, shown, None))
# Nor the cassette, which world.pieces writes with: Map Overlay has it under the same id.
out.append(('game_2', 'prop', 'toys', '29f1573c479c8cc479e91fb41aa0cdb4', 'Game 2', None))
dup = [k for k, n in collections.Counter(x[0] for x in out).items() if n > 1]
dupg = [k for k, n in collections.Counter(x[3] for x in out).items() if n > 1]
bad = [x[0] for x in out if not re.fullmatch(r'[a-z][a-z0-9_]{0,39}', x[0])]
if dup or dupg or bad: sys.exit('ids twice: %s; guids twice: %s; bad ids: %s' % (dup, dupg, bad))
out.sort()
with open(sys.argv[2], 'w') as f:
    f.write('# id\tkind\tgroup\tprefab\tlabel\n# Made by tools/spawn-table/make_table.py from the Sandbox catalog of Steam 1.2. An id never changes; a row is never removed.\n')
    for x in out: f.write('\t'.join(x[:5]) + '\n')
    for x in sorted(left): f.write('# left out: %s\t%s\t%s\n' % (x[0], x[3], x[5]))
print(len(out), 'ids;', collections.Counter(x[1] for x in out), '; left out', len(left))
