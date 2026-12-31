# uc/seams.py TILES LIST [x,z,r] : hair seams in the road of all tiles of LIST together: a corner of one road triangle that lies on an open edge of another (within 2 mm, 3 mm in height, over 4 mm from its ends), over tile borders too. A splinter under 2 mm counts, flat or turned over: it ties its neighbors' corners together. Must be 0 on traced asphalt; places = where
import sys,os,collections,numpy as np,shapely; os.environ.setdefault('OWEND','4300'); sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,ow
TL=sys.argv[1]; LI=[tuple(map(int,l.split(','))) for l in open('t/'+sys.argv[2]).read().replace(' ',',').split() if ',' in l]; w=list(map(float,sys.argv[3].split(','))) if len(sys.argv)>3 else None; TT=[]; WH=[]; tot=0; allt=0
for tx,tz in LI:
    f=os.path.join(TL,'t%d_%d.bin'%(tx,tz))
    if not os.path.exists(f): continue
    M,sl=seat.tile(f); allt+=sum(len(m[0]) for m in M if m is not None)
    if M[1] is None: continue
    T,S=M[1][:2]; s=np.array(sl[1])[np.array(S)]; tot+=len(T); n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); thin=np.linalg.norm(n,axis=1)<.0021*np.linalg.norm(np.roll(T,-1,1)-T,axis=2).max(1); k=((n[:,1]>.3*np.linalg.norm(n,axis=1))|thin)&(s<96); TT.append(T[k]); WH+=[(tx,tz)]*int(k.sum())
T=np.round(np.concatenate(TT).astype(float),4); WH=np.array(WH)
if w: c=T.mean(1); k=np.hypot(c[:,0]-w[0],c[:,2]-w[1])<w[2]; T,WH=T[k],WH[k]
v,i=np.unique(T.reshape(-1,3),axis=0,return_inverse=True); i=i.reshape(-1,3); e=np.concatenate([i[:,[0,1]],i[:,[1,2]],i[:,[2,0]]]); own=np.tile(np.arange(len(T)),3); kf=e[:,0]*(len(v)+1)+e[:,1]; kr=e[:,1]*(len(v)+1)+e[:,0]; op=~np.isin(kf,kr); o=e[op]; ow_=own[op]; k=o[:,0]!=o[:,1]; o,ow_=o[k],ow_[k]
A,B=v[o[:,0]],v[o[:,1]]; L=np.hypot(*(B-A)[:,[0,2]].T); VT=shapely.STRtree(shapely.points(v[:,0],v[:,2])); ed=shapely.linestrings(np.stack([A[:,[0,2]],B[:,[0,2]]],1)); q=VT.query(ed,predicate='dwithin',distance=.002); a,b=q; d=(B-A)[a]; p=v[b]-A[a]; f=(p[:,0]*d[:,0]+p[:,2]*d[:,2])/np.maximum(L[a]**2,1e-12); ok=(f*L[a]>.004)&((1-f)*L[a]>.004)&(abs(p[:,1]-d[:,1]*f)<.003); a,b,f=a[ok],b[ok],f[ok]; ok=(i[ow_[a]]!=b[:,None]).all(1); a,b,f=a[ok],b[ok],f[ok]   # (a triangle's own third corner is no neighbor's)
if len(a):   # the plain copies 3 cm below a painted triangle are no surface: an edge or a corner of one alone counts for nothing (a road triangle lies 2 to 4.5 cm above its middle)
    vq=np.isin(i,np.unique(b)); by=np.flatnonzero(vq.any(1)); qs=np.unique(np.concatenate([ow_[a],by])); c=T[qs].mean(1); Y=shapely.STRtree(shapely.polygons(T[:,:,[0,2]])); x_,t_=Y.query(shapely.points(c[:,0],c[:,2]),predicate='intersects'); n_=np.cross(T[t_,1]-T[t_,0],T[t_,2]-T[t_,0]); g_=abs(n_[:,1])>1e-6; x_,t_,n_=x_[g_],t_[g_],n_[g_]; y_=T[t_,0,1]-(n_[:,0]*(c[x_,0]-T[t_,0,0])+n_[:,2]*(c[x_,2]-T[t_,0,2]))/n_[:,1]-c[x_,1]; low=np.zeros(len(T),bool); low[qs[x_[(y_>.02)&(y_<.045)]]]=True
    top=np.zeros(len(v),bool); top[i[by[~low[by]]].ravel()]=True; ok=~low[ow_[a]]&top[b]; print('on copies below the surface (not counted)',int((~ok).sum())); a,b,f=a[ok],b[ok],f[ok]
P=v[b][:,[0,2]]; vt=collections.defaultdict(set)
for t in range(len(T)):
    for j in i[t]: vt[j].add(tuple(WH[t]))
cross=np.array([tuple(WH[ow_[x]]) not in vt[y] for x,y in zip(a,b)],bool) if len(a) else np.zeros(0,bool)
print('road triangles',tot,'of',allt,'in all; open edges',len(o),'; corners on a neighbor\'s edge',len(np.unique(np.c_[a,b],axis=0)) if len(a) else 0,', of them over a tile border',int(cross.sum()))
g=collections.Counter((round(x/30)*30,round(z/30)*30) for x,z in P); print([(k_,n) for k_,n in g.most_common(8)])
if cross.any() and os.environ.get('SEAMX'):
    SL=np.concatenate([np.array(seat.tile(os.path.join(TL,'t%d_%d.bin'%q))[1][1])[np.array(seat.tile(os.path.join(TL,'t%d_%d.bin'%q))[0][1][1])] for q in []]) if 0 else None; sx=float(os.environ['SEAMX']); J=[j for j in np.flatnonzero(cross) if abs(ow.sy([P[j]])[0,0]-sx)<4]; [print('  y %.3f s %.3f'%(ow.sy([P[j]])[0,1],ow.sy([P[j]])[0,0]),'edge of',tuple(int(x) for x in WH[ow_[a[j]]]),'from',ow.sy([A[a[j]][[0,2]],B[a[j]][[0,2]]]).round(3).tolist(),'corner of',sorted(tuple(int(z_) for z_ in y_) for y_ in vt[b[j]])) for j in J[:24]]
if cross.any(): g=collections.Counter(tuple(ow.sy([P[j]])[0].round(0).tolist()) for j in np.flatnonzero(cross)); st=collections.Counter(int(round(k[0]/4)*4) if np.isfinite(k[0]) else -1 for k in g.elements()); print('over borders at stations',st.most_common(14))
if len(a) and len(a)<40: [print('%.2f %.2f'%tuple(P[j]),'edge',round(L[a[j]],2),'m of tile',tuple(int(x) for x in WH[ow_[a[j]]]),'station',ow.sy([P[j]]).round(1).tolist()) for j in range(len(a))]
if len(a):   # a corner with road running on beneath it (a triangle that holds the point more than 5 mm inside, 0 to 6 cm lower) shows asphalt through the seam, not the ground
    Pu,iu=np.unique(np.c_[v[b],np.zeros(len(b))][:,:3].round(3),axis=0,return_index=True); near=np.unique(shapely.STRtree(shapely.polygons(T[:,:,[0,2]])).query(shapely.points(Pu[:,0],Pu[:,2]))[1]); back=np.zeros(len(Pu),bool)
    IN=shapely.buffer(shapely.polygons(T[near][:,:,[0,2]]),-.005); Y=shapely.STRtree(IN); x_,t_=Y.query(shapely.points(Pu[:,0],Pu[:,2]),predicate='within')
    for x,t in zip(x_,t_):
        q=T[near[t]]; n=np.cross(q[1]-q[0],q[2]-q[0]); h=q[0][1]-(n[0]*(Pu[x][0]-q[0][0])+n[2]*(Pu[x][2]-q[0][2]))/n[1]; back[x]|=-.002<=Pu[x][1]-h<=.06
    U=Pu[~back]; print('different corners',len(Pu),', with no road beneath',len(U)); np.save('uc/_bare.npy',U); g=collections.Counter((round(x/30)*30,round(z/30)*30) for x,_,z in U); print(' bare ones at',[(k_,n) for k_,n in g.most_common(12)])
