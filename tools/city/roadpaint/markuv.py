# markuv.py TILEDIR OUT.tsv tile tile ... : which faces of the road mesh stand still in the road texture's U (the shader's test for an arrow, letter, bar), by what they are.
#  Every triangle of a driving surface (slots with paint columns) whose three U differ by less than 2e-6; joined by shared corners into pieces; then: white / yellow / no paint by the texture column,
#  "thin strip" (a line laid as its own strip) or "large mark" by the piece's narrowest width; and the triangles whose U moves by less than 1 % of a normal road's (close to the limit, on neither side for sure)
import sys,os,collections,csv,numpy as np; C='C:/Users/mcgee/PSXWork/medians145/cs'; src=open(C+'/yelstep.py').read(); src=src[src.index('def tris(f):'):src.index('def stripes(f)')]; import zlib,struct; exec(src)
from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import connected_components
D,OUT=sys.argv[1:3]; COL=collections.defaultdict(list)
for l in open(C+'/out/paintcols.tsv'):
    w=l.rstrip('\n').split('\t')
    if w[0]=='c': COL[int(w[1])].append((float(w[3]),float(w[4]),int(w[2])))   # u0, u1, 1 = yellow
TOT=collections.Counter(); N=collections.Counter(); AR=collections.Counter(); ROWS=[]; gap=[]
for t in sys.argv[3:]:
    f='%s/t%s.bin'%(D,t)
    if not os.path.exists(f): print('missing',t); continue
    for m,s,T,U in tris(f):
        if s not in COL: continue
        p=np.ptp(U,axis=1).astype(float); a=.5*np.linalg.norm(np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]),axis=1); ok=a>1e-5
        # how fast U moves over the ground (per metre): height of the triangle over its U gradient
        e1=(T[:,1]-T[:,0])[:,[0,2]]; e2=(T[:,2]-T[:,0])[:,[0,2]]; det=e1[:,0]*e2[:,1]-e1[:,1]*e2[:,0]; d1=(U[:,1]-U[:,0]).astype(float); d2=(U[:,2]-U[:,0]).astype(float)
        with np.errstate(all='ignore'): g=np.hypot((d1*e2[:,1]-d2*e1[:,1]),(d2*e1[:,0]-d1*e2[:,0]))/np.abs(det)
        k=p<2e-6; TOT['all triangles']+=int(ok.sum()); TOT['U stands still']+=int((k&ok).sum()); n=(~k)&ok&(g<6e-4); TOT['near the limit']+=int(n.sum()); gap+=list(g[(~k)&ok])
        if n.any(): 
            for z in np.where(n)[0][:3]: ROWS.append((t,s,'near',round(T[z,:,0].mean(),1),round(T[z,:,2].mean(),1),round(a[z],4),float(U[z].mean()),float(g[z])))
        G=T[k&ok]; u=U[k&ok].mean(1)
        if not len(G): continue
        q=np.round(G.reshape(-1,3)*200).astype(np.int64); _,ix=np.unique(q,axis=0,return_inverse=True); ix=ix.reshape(-1,3); n=len(G); nv=ix.max()+1; M=coo_matrix((np.ones(3*n),(np.repeat(np.arange(n),3),ix.ravel())),shape=(n,nv)); lab=connected_components(M@M.T,directed=False)[1]
        for c in range(lab.max()+1):
            h=G[lab==c]; P=h.reshape(-1,3)[:,[0,2]]; A=.5*np.abs(np.cross(h[:,1]-h[:,0],h[:,2]-h[:,0])[:,1]).sum(); Q=P-P.mean(0); V=np.linalg.svd(Q,full_matrices=False)[2]; w=np.ptp(Q@V[1]); l=np.ptp(Q@V[0]); um=float(np.median(u[lab==c]))
            pc=[z for z in COL[s] if z[0]-1e-4<=um<=z[1]+1e-4]; kind='no paint' if not pc else ('yellow' if pc[0][2]==1 else 'white')
            wd=A/max(l,.01); sh='thin strip' if wd<.22 and w<.6 or wd<.16 else 'large mark'; N[kind,sh]+=1; AR[kind,sh]+=A; ROWS.append((t,s,kind+' '+sh,round(P[:,0].mean(),1),round(P[:,1].mean(),1),round(A,2),round(l,2),round(w,2)))
print(dict(TOT)); 
for k in sorted(N): print(k,N[k],'pieces %.0f m2'%AR[k])
g=np.array(gap); print('U per meter of the rest: 0.1 %% %.5f  1 %% %.5f  median %.4f'%tuple(np.percentile(g,[.1,1,50])))
csv.writer(open(OUT,'w',newline=''),delimiter='\t').writerows(ROWS)
