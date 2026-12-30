# lineplace.py WAYS "STREET"|piece,piece.. OUT.tsv : do the lines between the car lanes lie where the photo has them? Windows of 30 m; the photo is sampled along each lane line of the dump, 1.7 m to both sides; the shift that puts all lines of the direction on bright narrow stripes at once.
# state: ok (within 0.45 m), off (shift given, + = the photo's lines lie further left), not seen (no clear stripe: worn, shade, cars). First line: how much of the street was judged.
import sys; WY,ST,OUT=sys.argv[1:4]; sys.argv=['x']; import streetnum as S,isl,mos,numpy as np,collections,csv
from street import at,tan
from scipy.ndimage import map_coordinates,gaussian_filter1d
c=S.city(); ids=[int(z) for z in ST.split(',')] if ST[0].isdigit() else [e['i'] for e in c.E if e['name']==ST and not e['link']]; I=set(ids); LN=collections.defaultdict(list)
def lat(i,P):
    G=np.array(c.P[i]); d=G[1:]-G[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); cu=np.r_[0,np.cumsum(l)]; o=[]
    for p in P:
        t=np.clip(((p-G[:-1])*d).sum(1)/l**2,0,1); q=G[:-1]+d*t[:,None]; k=np.hypot(*(q-p).T).argmin(); o.append((cu[k]+t[k]*l[k],(d[k][0]*(p-q[k])[1]-d[k][1]*(p-q[k])[0])/l[k]))
    o=np.array(o); return o if o[0,0]<=o[-1,0] else o[::-1]
for t,k,_,P in isl.ways(WY):
    if t=='L' and k[0] in I: LN[k[0],k[1]>0].append(lat(k[0],np.array(P,float)))
D=np.arange(-1.7,1.701,.05); R=[]; K=collections.Counter(); W=30.; KP=12.
for i in ids:
    L=c.L[i]; n=max(1,int(round(L/W))); w=L/n
    for m in range(n):
        a,b=m*w,(m+1)*w; s=np.arange(a+.05,b,.1); P=np.array(at(c.P[i],s)); g=np.arange(a,b+1,2.); T=np.array([tan(c.P[i],min(z,L)) for z in g]); t=np.c_[np.interp(s,g,T[:,0]),np.interp(s,g,T[:,1])]; t/=np.hypot(*t.T)[:,None]; N=np.c_[-t[:,1],t[:,0]]
        cx,cz=(P.min(0)+P.max(0))/2; M=max(np.ptp(P[:,0]),np.ptp(P[:,1]))+44; Q=int(M*KP); ph=None
        for dr in(True,False):
            Y=[np.where((s>=q[0,0]-.3)&(s<=q[-1,0]+.3),np.interp(s,q[:,0],q[:,1]),np.nan) for q in LN.get((i,dr),[])]
            Y=[y for y in Y if np.isfinite(y).sum()>60]
            if not Y: continue
            K['all']+=w
            if len(Y)<2: K['one lane only']+=w; R.append((i,round(a),round(b),'ab' if dr else 'ba',1,'one lane','','','')); continue
            Y=sorted(Y,key=lambda y:-np.nanmean(y))
            if ph is None: ph=np.array(mos.pmos(cx,cz,M,Q)[0]).astype(float).mean(-1); ph[ph==0]=np.nan
            Z=[]
            for y,z in zip(Y,Y[1:]):
                v=(y+z)/2; ok=np.isfinite(v)&(np.abs(y-z)<5.5)
                if ok.sum()<80: continue
                X=P[ok][:,None,:]+N[ok][:,None,:]*(v[ok][:,None]+D[None,:])[...,None]; A=map_coordinates(np.nan_to_num(ph,nan=128),[((cz+M/2)-X[...,1])*Q/M,(X[...,0]-(cx-M/2))*Q/M],order=1)
                A=A-np.median(A,1)[:,None]; H=gaussian_filter1d(A,1.2,axis=1); r=7; H=H-.5*(np.roll(H,r,1)+np.roll(H,-r,1)); H[:,:r]=0; H[:,-r:]=0; H=np.clip(H,-30,30); q=np.percentile(H,86,axis=0); md=np.median(q[r:-r]); mad=np.median(np.abs(q[r:-r]-md))+.6; Z.append((q-md)/mad)
            if not Z: K['not seen']+=w; continue
            z=np.mean([np.clip(x,-3,14) for x in Z],0); k=int(z.argmax()); pk=z[k]; z0=z[np.abs(D)<.46].max()
            st='not seen' if pk<4 else 'ok' if abs(D[k])<=.45 or z0>.8*pk else 'off'
            K[st]+=w; R.append((i,round(a),round(b),'ab' if dr else 'ba',len(Y),st,round(float(D[k]),2),round(float(pk),1),round(float(z0),1)))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','from','to','direction','lanes','state','photo lies further left by m','strength','strength at the plan place')]+R)
A=K['all']; J=K['ok']+K['off']; print('%s: lines judged on %.0f of %.0f m of roadway (%.0f %%); not seen %.0f, one lane only %.0f'%(ST[:40],J,A,100*J/max(A,1),K['not seen'],K['one lane only'])); print('of the judged: on the photo line %.1f %%, off %.1f %% (%.0f m)'%(100*K['ok']/max(J,1),100*K['off']/max(J,1),K['off']))
