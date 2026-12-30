# Dumps the Sandbox catalog (props and vehicles) with prefab GUIDs, root components and the script classes of the whole
# prefab. A dev tool: it needs UnityPy, a Steam install and the index files of the workspace's
# scratch/disasters-research/effects/ (fx.py, bundle_index.json, keymap.json). Single process, reads only the bundles it
# needs. The committed spawnables.tsv is the source of truth; this is only run to make new rows.
# Usage: cd <those index files' folder> && python3 /abs/path/dump_catalog.py /abs/out.json
import sys; sys.path.insert(0,'.')
from fx import *
l=L()
ks=sorted(k for k in KM if '/PropMenu/' in k and k.endswith('_SandboxMenuPropScriptableObject.asset'))
def all_scripts(sf, go):
    """Script class names on the root and every child, inactive ones too, and how many children could not be read."""
    names, missing, todo = set(), 0, [(sf, go)]
    while todo:
        sf, go = todo.pop()
        for c in go['m_Component']:
            co = l.deref(sf, c['component'])
            if co is None:
                missing += 1
                continue
            t = co.type.name
            if t == 'MonoBehaviour':
                names.add(l.script(co.assets_file, l.tt(co)))
            elif t in ('Transform', 'RectTransform'):
                for ptr in l.tt(co)['m_Children']:
                    child = l.deref(co.assets_file, ptr)
                    owner = None if child is None else l.deref(child.assets_file, l.tt(child)['m_GameObject'])
                    if owner is None: missing += 1
                    else: todo.append((owner.assets_file, l.tt(owner)))
    return sorted(names), missing
out=[]
for k in ks:
    sf,o=l.find(k); d=l.tt(o)
    parts=k.split('/PropMenu/')[1].split('/')
    g=d['propPrefab']['m_AssetGUID']
    row={'spawner':parts[0],'category':parts[1],'asset':d['m_Name'],'guid':g}
    try:
        psf,po,b=find_guid(l,g)
        go=l.tt(po); row['prefab']=go['m_Name']; scripts=[]; types=[]
        for c in go['m_Component']:
            co=l.deref(psf,c['component'])
            if co is None: continue
            t=co.type.name
            if t=='MonoBehaviour': scripts.append(l.script(co.assets_file,l.tt(co)))
            else: types.append(t)
        row['root_scripts']=sorted(scripts); row['root_types']=sorted(types)
        row['all_scripts'], missing = all_scripts(po.assets_file, go)
        if missing: row['unread_children'] = missing
    except Exception as e:
        row['error']=repr(e)[:120]
    out.append(row)
json.dump(out,open(sys.argv[1],'w'),indent=0)
print(len(out))
