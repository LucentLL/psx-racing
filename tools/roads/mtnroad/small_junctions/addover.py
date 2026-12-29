# addover.py <joined.json> <piece.json> : a piece laid again with a bridge over the race road (T.OVERS): the bridge, the two roads behind it, its open ground and the lowered ground under it into the joined file
import sys,json; o,b=(json.load(open(f)) for f in sys.argv[1:3]); have={(r['name'],r['xz'][0],r['xz'][1]) for r in o['roads']}
o['overs']=b['overs']; n=0
for r in b['roads']:
    if r['name'] and r['name'] in {q['name'] for q in b['overs']} and (r['name'],r['xz'][0],r['xz'][1]) not in have: o['roads'].append(r); n+=1
o['clear']=(o.get('clear') or [])+[c for c in b['clear'] if c not in (o.get('clear') or [])]; at={(x,z):i for i,(x,z) in enumerate(zip(o['gx'],o['gz']))}; k=0; new=0
for x,z,s,r,g in zip(b['gx'],b['gz'],b['sd'],b['ry'],b['gy']):
    i=at.get((x,z))
    if i is not None and g<o['gy'][i]-.05: o['gy'][i]=g; k+=1
json.dump(o,open(sys.argv[1],'w'),separators=(',',':'),allow_nan=False); print('bridges',len(o['overs']),'roads added',n,'ground lowered at',k,[{a:(round(v,2) if isinstance(v,float) else v) for a,v in q.items() if a!='p'} for q in o['overs']])
