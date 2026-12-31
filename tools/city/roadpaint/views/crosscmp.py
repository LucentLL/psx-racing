# crosscmp.py TILES_BEFORE TILES_AFTER CITY OUT : every crossing in the tiles, painted pieces before | after, what came, what went, what lies double (two painted sheets at one height)
import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']
import numpy as np,struct; import lapview as V; from scipy.ndimage import label,binary_dilation as BD
import street as St
g=V.tiles(); c=St.City(A[2]); P=10.; HV=[{tuple(map(int,f[1:-4].split('_'))) for f in os.listdir(a) if f.endswith('.bin')} for a in A[:2]]; HV=HV[0]&HV[1]; T0=g['tris']; CA={}
def tri(d,x,z):
    k=(d,x,z)
    if k not in CA:
        if len(CA)>14: CA.pop(next(iter(CA)))
        g['bake']=A[d]; 
        try: CA[k]=T0(x,z)
        except FileNotFoundError: CA[k]=[]
    return CA[k]
def view(d,x,z,h):   # top height, paint of the top (0 none 1 white 2 yellow), how many painted sheets within 4 cm of the top
    n=int(2*h*P); X0,Z0=x-h,z-h; H=np.full((n,n),-1e9); C=np.zeros((n,n),int); Z=[]
    for tx in range(int((x-h)//256)-1,int((x+h)//256)+2):
        for tz in range(int((z-h)//256)-1,int((z+h)//256)+2):
            for m,s,t,u in tri(d,tx,tz):
                lo=t.min(1); hi=t.max(1); ok=(hi[:,0]>X0)&(lo[:,0]<x+h)&(hi[:,2]>Z0)&(lo[:,2]<z+h)
                for a,uu,l,q in zip(t[ok],u[ok],lo[ok],hi[ok]):
                    D=(a[1,0]-a[0,0])*(a[2,2]-a[0,2])-(a[2,0]-a[0,0])*(a[1,2]-a[0,2])
                    if abs(D)<1e-9: continue
                    i0,i1=max(0,int((l[0]-X0)*P)),min(n,int((q[0]-X0)*P)+2); j0,j1=max(0,int((l[2]-Z0)*P)),min(n,int((q[2]-Z0)*P)+2)
                    if i1<=i0 or j1<=j0: continue
                    X=(X0+(np.arange(i0,i1)+.5)/P-a[0,0])[None]; Y=(Z0+(np.arange(j0,j1)+.5)/P-a[0,2])[:,None]
                    w1=(X*(a[2,2]-a[0,2])-(a[2,0]-a[0,0])*Y)/D; w2=((a[1,0]-a[0,0])*Y-X*(a[1,2]-a[0,2]))/D; k=(w1>=0)&(w2>0)&(w1+w2<=1)
                    if not k.any(): continue
                    y=a[0,1]+w1*(a[1,1]-a[0,1])+w2*(a[2,1]-a[0,1]); cc=np.zeros(k.shape,int)
                    if m==1:
                        U=uu[0]+w1*(uu[1]-uu[0])+w2*(uu[2]-uu[0])
                        for e in g['cols'].get(s,()): cc[(U>=e[1])&(U<=e[2])]=e[0]+1
                    S_=(slice(j0,j1),slice(i0,i1)); b=k&(y>H[S_]+1e-5); H[S_][b]=y[b]; C[S_][b]=cc[b]
                    if (cc[k]>0).any(): Z.append((S_,k&(cc>0),y))
    N=np.zeros((n,n),int)
    for S_,k,y in Z: N[S_]+=k&(y>H[S_]-.04)
    return H,C,N
if __name__=='__main__':
    PL=V.lap7.final()[0]; LAP={i for r in PL.values() for i,_ in r.ch}; nd={}
    for e in c.E:
        for n in(e['a'],e['b']): nd.setdefault(n,[]).append(e)
    out=[]
    for n,q in sorted(nd.items()):
        if len(q)<3 or not any(e['i'] in LAP for e in q): continue
        p=np.array(c.P[q[0]['i']],float)[:,:2]; x,z=p[0] if q[0]['a']==n else p[-1]
        if (int(x//256),int(z//256)) not in HV: continue
        a=view(0,x,z,30.); b=view(1,x,z,30.); ca=label(a[1]>0,np.ones((3,3)))[1]; cb=label(b[1]>0,np.ones((3,3)))[1]
        new=(b[1]>0)&~BD(a[1]>0,iterations=2); gone=(a[1]>0)&~BD(b[1]>0,iterations=2); kn=label(BD(new,iterations=2))[1]; kg=label(BD(gone,iterations=2))[1]; dbl=[(v[2]>=2).sum()/P/P for v in(a,b)]
        R=(n,round(float(x),1),round(float(z),1),len(q),ca,cb,kn,round(new.sum()/P/P,2),kg,round(gone.sum()/P/P,2),round(dbl[0],2),round(dbl[1],2),next((e['name'] for e in q if e['name'] and e['i'] not in LAP),'')); out.append(R)
        if R[6] or R[8] or R[11]>R[10]+.05: print(*R,sep='\t',flush=True)
    open(A[3],'w',newline='\n').write('node\tx\tz\tarms\tpieces_before\tpieces_after\tnew\tnew_m2\tgone\tgone_m2\tdouble_before_m2\tdouble_after_m2\tside_street\n'+'\n'.join('\t'.join(map(str,q)) for q in out)+'\n'); print(len(out),'crossings compared,',sum(1 for q in out if q[6] or q[8]),'changed')
