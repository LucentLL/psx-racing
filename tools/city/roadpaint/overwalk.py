# overwalk.py STRIPS.json CROSSINGS.json.. : lines that lie on a crosswalk
import json,sys; from shapely import geometry as G; W=[]
for f in sys.argv[2:]:
    for o in json.load(open(f))['crosswalks']:
        k=[k for k in o if k in('poly','ring','corners','polygon')]; W.append((o,G.Polygon(o[k[0]]) if k else G.LineString([o['p0'],o['p1']]).buffer(o.get('width_m',o.get('width',3))/2,cap_style=2)))
for i,o in enumerate(json.load(open(sys.argv[1]))):
    if len(o['pts'])<2 or o['kind'] in('stop bar','crosswalk'): continue
    l=G.LineString(o['pts'])
    for w,p in W:
        a=l.intersection(p).length
        if a>.3: print(i,o['road'],o['kind'],o['style'],o['from_m'],o['to_m'],'%.1f m on the crosswalk at'%a,w.get('at_m'),w.get('side_street',''))
