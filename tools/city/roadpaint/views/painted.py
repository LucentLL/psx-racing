# painted.py TILES [OUT.tsv] : drawn = laid. Every line and arrow of the profiles that lies in one of these finished tiles, looked for in the tile: stretches without paint (solid 4 m, dots 9 m, broken 20 m), arrows without paint
import sys,os; A=sys.argv[1:]; os.environ['PX']='10'; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from scipy.ndimage import binary_dilation as BD
g=V.tiles(); O=V.lap7.final()[0]; PF=V.lap7.PF; P=int(V.PX); H=16.; HV={tuple(map(int,f[1:-4].split('_'))) for f in os.listdir(A[0]) if f.endswith('.bin')}; R_=[]
src=open('prof2plan.py',encoding='utf-8').read(); src=src[src.index("nt=lambda r,g:"):src.index("    ARR[nm]=q\n")+len("    ARR[nm]=q\n")]; NS=dict(O=O,PF=PF,np=np,WARN=[],LOG=[]); exec(src,NS); ARR=NS['ARR']
def runs(b):
    k=np.flatnonzero(np.diff(np.r_[0,b.astype(int),0])); return list(zip(k[::2],k[1::2]))
for nm,r in O.items():
    n=len(r.g); M=r.B.M; IN=np.array([(int(x//256),int(z//256)) in HV and all((int((x+u)//256),int((z+v)//256)) in HV for u in(-4,4) for v in(-4,4)) for x,z in M]); L=[l for l in r.lines()]
    for a,b in runs(IN):
        for a0 in range(a,b,100):
            b0=min(b,a0+100)
            if b0-a0<4: continue
            s,y,X=V.frame(r,a0,b0,-H,H); I=V.game(X,np.zeros(X.shape[1])+1.,g).astype(int); W=(I.min(2)>190); Y=(I[...,0]>190)&(I[...,2]<120); W=BD(W,iterations=3); Y=BD(Y,iterations=3); G_=(np.ptp(I,axis=2)<14)&(I.mean(2)>50)&(I.mean(2)<110)   # pavement
            for l in L:
                col,ds=l[3],l[4]
                if col=='y' and not getattr(r,'two',None): continue
                y_=np.asarray(l[0],float); hit=np.full(b0-a0,-1)
                for j in range(max(a0,int(max(0,l[1]))),min(b0,int(l[2]))):
                    if not np.isfinite(y_[j]) or abs(y_[j])>H-.5: continue
                    c0=int((j-a0)*P); rw=int((H-y_[j])*P); hit[j-a0]=int((W if col=='w' else Y)[max(0,rw-1):rw+2,c0:c0+P].any())
                need={0:4,1:20,2:9}.get(ds,6)
                for u,v in runs(hit==0):
                    pv=np.mean([G_[min(I.shape[0]-1,max(0,int((H-y_[a0+t])*P)+d_)),int(t*P)+5] for t in range(u,v) if np.isfinite(y_[a0+t]) and abs(y_[a0+t])<H-.6 for d_ in(-6,6)] or [0]) if v>u else 0
                    if v-u>=need and pv>.6: q=a0+(u+v)//2; x=r.xy(y_)[min(q,n-1)]; R_.append((nm,a0+u,a0+v,'%s%d'%(col,ds),'%.1f'%x[0],'%.1f'%x[1]))
            for z,st,cd in ARR.get(nm,()):
                if not a0+3<=st<b0-3: continue
                bb=next((q for q in r.band if q[0] is z),None); j=int(round(st)); yy=(np.asarray(bb[1],float)[j]+np.asarray(bb[2],float)[j])/2 if bb is not None else np.nan
                if not np.isfinite(yy) or abs(yy)>H-2: continue
                c=int((st-a0)*P); rw=int((H-yy)*P); w=(I.min(2)>190)[max(0,rw-8):rw+9,max(0,c-15):c+16].mean()
                if w<.04 and G_[max(0,rw-8):rw+9,max(0,c-15):c+16].mean()>.6: x=M[j]+r.B.N[j]*yy; R_.append((nm,round(st),round(st),'arrow %d'%cd,'%.1f'%x[0],'%.1f'%x[1]))
for q in R_: print(*q,sep='\t')
if len(A)>1: open(A[1],'w',newline='\n').write('\n'.join('\t'.join(map(str,q)) for q in R_)+'\n')
