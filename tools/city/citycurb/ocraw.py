# ocraw.py EXT.bin OUT.npz k/n : for every street piece (no ramps, freeways, bridges, tunnels) the surveyed pavement edge left and right of the map's line every 4 m (the stations of PSX_EXT_DUMP), raw
import os,sys,time,numpy as np; 
import cmap as S,shapely
E=S.E; k,n=map(int,sys.argv[3].split('/')); X=np.fromfile(sys.argv[1],np.dtype([('i','<i4'),('s','<f4'),('l','<f4'),('r','<f4')])); cut=np.nonzero(np.diff(X['i']))[0]+1; X={int(a['i'][0]):a for a in np.split(X,cut)}; R=[]; t0=time.time(); c=0
for e in E:
    i=e['i']
    if i%n!=k or i not in X or e['cls']==5 or e['link'] or e['bridge'] or e['tunnel'] or e['L']<4: continue
    c+=1
    if c%1000==0: print(k,c,'%.0f s'%(time.time()-t0),flush=True)
    s=X[i]['s'].astype(float); P=S.at(e['pts'],e['d'],s); U=S.at(e['pts'],e['d'],np.minimum(s+1.5,e['L']))-S.at(e['pts'],e['d'],np.maximum(s-1.5,0)); U/=np.hypot(U[:,0],U[:,1])[:,None]+1e-9; NL=np.column_stack([-U[:,1],U[:,0]])
    lo,hi=P.min(0)-42,P.max(0)+42; g=[shapely.make_valid(q) for a,_,q in S.G.query(*lo,*hi) if a=='Edge-of-Pavement']; D=np.full((2,len(s)),np.nan)
    if g:
        pv=shapely.unary_union(g); shapely.prepare(pv)
        for m,sg in ((0,1),(1,-1)):
            N=NL*sg; I=shapely.intersection(shapely.linestrings(np.stack([P,P+N*40],1)),pv)
            for q,gm in enumerate(I):
                r=[]
                for a,b in sorted((float((np.array(o.coords[0])-P[q])@N[q]),float((np.array(o.coords[-1])-P[q])@N[q])) for o in (gm.geoms if hasattr(gm,'geoms') else [gm]) if o.geom_type=='LineString' and not o.is_empty):
                    if r and a-r[-1][1]<.25: r[-1][1]=max(b,r[-1][1])
                    else: r.append([a,b])
                if r and r[0][0]<=.6 and r[0][1]<=38: D[m,q]=r[0][1]
    R.append(np.column_stack([np.full(len(s),i),s,X[i]['l'],X[i]['r'],D[0],D[1],P,NL]))
np.savez_compressed(sys.argv[2],np.concatenate(R)); print(k,'done',c,'%.0f s'%(time.time()-t0))
