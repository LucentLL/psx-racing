# yeltile.py TILES PROFILE OUT.tsv : along every road of the profile, is the yellow line of the table painted in the finished tiles? gaps over 15 ft that are not openings of the median. Second column group: what the photo shows there (tmp/yelphoto.tsv)
import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']; import csv,numpy as np,lapview as V
from collections import defaultdict
g=V.tiles(); D=defaultdict(list)
for r in csv.DictReader(open(A[1]),delimiter='\t'):
    if r['yellow_x']: D[r['road']].append(r)
f=open(A[2],'w',newline='\n'); f.write('road\tfrom_m\tto_m\tgap_ft\tx\tz\n'); tot=0
for k,v in D.items():
    if k.endswith(('>','<')) or k.startswith(('Slip','Link','Ramp')): continue
    s=np.array([float(r['station_m']) for r in v]); Y=np.array([[float(r['yellow_x']),float(r['yellow_z'])] for r in v]); op=np.array([r['open_at_the_median']=='1' for r in v],float); u=np.arange(0,s[-1],.5)
    X=np.stack([np.interp(u,s,Y[:,j]) for j in(0,1)],-1); T=np.gradient(X,axis=0); T/=np.maximum(np.hypot(*T.T),1e-6)[:,None]; N=np.stack([-T[:,1],T[:,0]],-1); o=np.arange(-.75,.76,.05); G=X[None]+N[None]*o[:,None,None]; C=V.game(G,u,g).astype(int)
    y=((C[...,0]>200)&(C[...,2]<90)&(C[...,1]>120)).any(0); O=np.interp(u,s,op)>.01; b=(C.sum(-1)<60).all(0); bad=~y&~O&~b; i=0; n=0
    while i<len(u):
        if bad[i]:
            j=i
            while j+1<len(u) and bad[j+1]: j+=1
            if u[j]-u[i]>4.5: n+=1; f.write('%s\t%.0f\t%.0f\t%.0f\t%.0f\t%.0f\n'%(k,u[i],u[j],(u[j]-u[i])/.3048,*X[(i+j)//2]))
            i=j+1
        else: i+=1
    tot+=n; print(k,'%.0f m, open %.0f m, no tile %.0f m, yellow painted on %.1f %% of the rest, gaps %d'%(u[-1],O.sum()/2,(b&~O).sum()/2,100*y[~O&~b].mean() if (~O&~b).any() else 0,n),flush=True)
print(tot,'gaps over 15 ft')
