# citycurb.py EXT.bin OUT.tsv [k/n] : every street of the city as the bake builds it (PSX_EXT_DUMP: left and right pavement edge every 4 m) against the county's surveyed curb. No tile, no picture needed.
# A station counts where the survey has pavement under the line and the ray to that side leaves it once within 40 m, from 12 m behind the crossing; its value is the median of five (a driveway or a side street's mouth does not count).
# side: out = the street's own curb, in = towards the other half of a divided street. + = built wider than the survey, - = narrower. KIND second = the pavement goes on behind a median and no line of the map lies there.
import os,sys,math,json,glob,time,numpy as np; 
import cmap as S,shapely; from shapely.geometry import LineString
from scipy.ndimage import median_filter
E=S.E; k,n=map(int,(sys.argv[3] if len(sys.argv)>3 else '0/1').split('/')); X=np.fromfile(sys.argv[1],np.dtype([('i','<i4'),('s','<f4'),('l','<f4'),('r','<f4')])); cut=np.nonzero(np.diff(X['i']))[0]+1; X={int(a['i'][0]):a for a in np.split(X,cut)}
def twinside(e):
    if not e['oneway'] or not e['name']: return None
    P=e['pts']; p,u=S.at(P,e['d'],[e['L']/2,min(e['L']/2+2,e['L'])]); u=u-p; u/=np.hypot(*u)+1e-9; nl=np.array([-u[1],u[0]]); best=None
    for j in S.ETREE.query(shapely.box(*(p-45),*(p+45))):
        q=E[int(j)]
        if q is e or not q['oneway'] or q['link'] or q['name']!=e['name'] or q['L']<4: continue
        g=S.ETREE.geometries[int(j)]; t=g.project(shapely.Point(p)); a,b=(np.array(g.interpolate(x).coords[0]) for x in (max(t-2,0),min(t+2,g.length))); w=b-a; w/=np.hypot(*w)+1e-9; c=np.array(g.interpolate(t).coords[0])-p; d=float(c@nl)
        if w@u<-.7 and abs(float(c@u))<8 and 3<abs(d)<42 and (best is None or abs(d)<abs(best)): best=d
    return None if best is None else ('L' if best>0 else 'R')
W=open(sys.argv[2],'w',encoding='utf-8'); W.write('piece\tname\tcls\tkind\tside\ts\tx\tz\tbuilt\tsurvey\toff\tsecond\n'); t0=time.time(); c=0
for e in E:
    i=e['i']
    if i%n!=k or i not in X or e['L']<28 or e['bridge'] or e['tunnel']: continue
    c+=1
    if c%1000==0: print(k,c,'%.0f s'%(time.time()-t0),flush=True)
    x=X[i]; m=(x['s']>12)&(x['s']<e['L']-12); x=x[m]
    if not len(x): continue
    s=x['s'].astype(float); P=S.at(e['pts'],e['d'],s); U=S.at(e['pts'],e['d'],np.minimum(s+1.5,e['L']))-S.at(e['pts'],e['d'],np.maximum(s-1.5,0)); U/=np.hypot(U[:,0],U[:,1])[:,None]+1e-9; NL=np.column_stack([-U[:,1],U[:,0]])
    lo,hi=P.min(0)-42,P.max(0)+42; g=[shapely.make_valid(q) for a,_,q in S.G.query(*lo,*hi) if a=='Edge-of-Pavement']
    if not g: continue
    pv=shapely.unary_union(g); shapely.prepare(pv); tw=twinside(e)
    for side,sg,built in (('L',1,x['l']),('R',-1,x['r'])):
        N=NL*sg; ray=shapely.linestrings(np.stack([P,P+N*40],1)); I=shapely.intersection(ray,pv); d=np.full(len(s),np.nan); sec=np.full(len(s),np.nan)
        for q,gm in enumerate(I):
            seg=sorted((float((np.array(o.coords[0])-P[q])@N[q]),float((np.array(o.coords[-1])-P[q])@N[q])) for o in (gm.geoms if hasattr(gm,'geoms') else [gm]) if o.geom_type=='LineString' and not o.is_empty); r=[]
            for a,b in seg:
                if r and a-r[-1][1]<.25: r[-1][1]=max(b,r[-1][1])
                else: r.append([a,b])
            if not r or r[0][0]>.6 or r[0][1]>38: continue
            d[q]=r[0][1]
            if len(r)>1 and .25<=r[1][0]-r[0][1]<=9 and 2.8<=r[1][1]-r[1][0]<=16: sec[q]=r[1][1]
        ok=~np.isnan(d)
        if not ok.any(): continue
        dd=np.array([np.nanmedian(d[max(0,q-2):q+3]) if ok[q] else np.nan for q in range(len(d))]); kind='in' if tw==side else 'out'
        if e['link']: kind='ramp '+kind
        elif e['cls']==5: kind='freeway '+kind
        for q in np.nonzero(ok)[0]: W.write('%d\t%s\t%d\t%s\t%s\t%.0f\t%.1f\t%.1f\t%.2f\t%.2f\t%.2f\t%s\n'%(i,e['name'],e['cls'],kind,side,s[q],*(P[q]+N[q]*dd[q]),built[q],dd[q],built[q]-dd[q],'' if np.isnan(sec[q]) else '%.1f'%sec[q]))
W.close(); print(k,'done',c,'%.0f s'%(time.time()-t0))
