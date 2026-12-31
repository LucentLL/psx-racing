# twice.py MAIN.json LEG.json.. : pieces of the leg files that lie on paint of the main file (same color, within .8 m), or hatching beside hatching
import json,sys; from shapely import geometry as G; from shapely.strtree import STRtree
M=[o for o in json.load(open(sys.argv[1])) if len(o['pts'])>1]; g=[G.LineString(o['pts']) for o in M]; T=STRtree(g)
for f in sys.argv[2:]:
    for o in json.load(open(f)):
        if len(o['pts'])<2: continue
        l=G.LineString(o['pts']); r=3 if 'hatch' in o['kind'] else .8; H=[i for i in T.query(l.buffer(r)) if M[i]['col']==o['col'] and not(('hatch' in o['kind'])^('hatch' in M[i]['kind']))]
        for i in H:
            a=l.intersection(g[i].buffer(r)).length
            if a>.4*l.length or a>4: print(f.split('/')[-1],o['road'][:28],o['kind'],o['from_m'],o['to_m'],'| main',i,M[i]['road'][:26],M[i]['kind'],M[i]['style'],M[i]['from_m'],M[i]['to_m'],'%.0f of %.0f m'%(a,l.length))
