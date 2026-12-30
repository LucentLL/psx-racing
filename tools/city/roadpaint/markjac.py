# markjac.py TILEDIR tile ... : the paint faces of the road mesh by the shader's own number "jac" (how true the road texture lies on the road: 1 = as on a full ribbon, 0 = a mark cut from one spot), lines and marks apart by the painted width.
import sys; A=sys.argv[1:]; s=open('markuv.py').read(); s=s[:s.index('TOT=')]; sys.argv=['x',A[0],'x']; exec(s)
WD=dict(zip('tw2 tw3t tw4 tw5t tw6 ow1 ow2 ow3 ow4 r1 r2 r3 xw2 xw3 xw4 mw2 mw3 mw4 mw5 mw6 tw7t ow5 xw5'.split(),[2*3.66+.6,3*3.66+.6,4*3.66+.6,5*3.66+.6,6*3.66+.6]+[n*3.66+.6 for n in(1,2,3,4)]+[n*3.66+2.4 for n in(1,2,3)]+[n*3.66+3.3 for n in(2,3,4)]+[n*3.66+4.2 for n in(2,3,4,5,6)]+[7*3.66+.6,5*3.66+.6,5*3.66+3.3])); WL=list(WD.values())
PR={int(l.split('\t')[1]):int(l.rstrip('\n').split('\t')[6]) for l in open(C+'/out/paintcols.tsv') if l[0]=='c'}
B=[1e-4,.02,.05,.1,.2,.3,.45,.6,.8,1.25,1.8,99]; H=collections.Counter(); EX=collections.defaultdict(list)
for t in A[1:]:
    for m,s,T,U in tris('%s/t%s.bin'%(D,t)):
        if s not in COL: continue
        W=WL[PR[s]]; e1=(T[:,1]-T[:,0])[:,[0,2]]; e2=(T[:,2]-T[:,0])[:,[0,2]]; det=e1[:,0]*e2[:,1]-e1[:,1]*e2[:,0]; d1=(U[:,1]-U[:,0]).astype(float); d2=(U[:,2]-U[:,0]).astype(float); ar=np.abs(det)/2
        with np.errstate(all='ignore'): g=W*np.hypot((d1*e2[:,1]-d2*e1[:,1]),(d2*e1[:,0]-d1*e2[:,0]))/np.abs(det)
        for u0,u1,k in COL[s]:
            q=(U.min(1)>=u0-1e-3)&(U.max(1)<=u1+1e-3)&(ar>1e-3)
            L=np.stack([np.linalg.norm(T[:,(i+1)%3]-T[:,i],axis=1) for i in range(3)],1).max(1); wd=2*ar/np.maximum(L,1e-3)   # the triangle's height on its longest side = the strip's width
            for z in np.where(q)[0]:
                b=int(np.searchsorted(B,g[z])); w='line' if wd[z]<.22 and L[z]>3*wd[z] else 'broad'; key=(['white','yellow'][k],w,b); H[key]+=ar[z]
                if ar[z]>.05: EX[key].append((t,s,round(float(T[z,:,0].mean()),1),round(float(T[z,:,2].mean()),1),round(float(ar[z]),2),round(float(L[z]),1),round(float(wd[z]),2)))
print('jac up to   '+' '.join('%6g'%b for b in B))
for c in('white','yellow'):
    for w in('line','broad'): print('%-6s %-6s'%(c,w),' '.join('%6.1f'%H[c,w,b] for b in range(len(B))),'m2')
for k in sorted(EX):
    if k[1]=='broad' and k[2]>0 or k[1]=='line' and k[2]<5: e=EX[k]; print(k,len(e),e[::max(1,len(e)//3)][:3])
