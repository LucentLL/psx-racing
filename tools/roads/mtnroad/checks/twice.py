# twice.py <wide.json> <stage prefix> : a side road of a laid piece that runs on top of a road the stage keeps (or of another of its own): both would be built, one through the other. Counted: metres of a drive's middle, past its first 6 m, within 2.2 m of the other's middle for more than 6 m on end
import sys,json,numpy as np,shapely; from stages import Stage
d=json.load(open(sys.argv[1])); S=Stage(sys.argv[2]); side=json.load(open(S.dir+f'/{sys.argv[2]}_side.json') if hasattr(S,'dir') else open(__import__('os').environ.get('PSX_MTN_TREE','').rstrip('/')+'/Assets/PSXRacing/Art/'+__import__('stages').ART[sys.argv[2]]+f'/{sys.argv[2]}_side.json')); drop=[float(x) if not isinstance(x,dict) else float(x.get('st',-1)) for x in d['drop']]
L=lambda r:np.array(r['xz'],float).reshape(-1,2)
keep=[r for r in side['roads'] if not any(abs(r['st']-a)<.6 for a in drop)]; own=[r for r in d['roads']]; bad=[]
P=[(('stage',r),shapely.LineString(L(r))) for r in keep if len(r['xz'])>3]+[(('own',r),shapely.LineString(L(r))) for r in own if len(r['xz'])>3]
for (k,r),l in P:
    if k!='own' or r.get('cont')!=3: continue
    s=np.arange(6,min(l.length,80),.5)
    if len(s)<4: continue
    q=shapely.line_interpolate_point(l,s)
    for (k2,r2),l2 in P:
        if r2 is r or (k2=='own' and id(r2)<id(r)): continue
        n=shapely.distance(l2,q)<2.2; run=best=0
        for a in n: run=run+1 if a else 0; best=max(best,run)
        if best*.5>6: bad.append((r['name'] or r['cls'],round(r['st']),k2,r2['name'] or r2['cls'],round(r2['st'],1),best*.5))
print('FAIL' if bad else 'ok  ',sys.argv[1].split('/')[-1],'side roads on top of another road:',len(bad),bad[:12]); sys.exit(1 if bad else 0)
