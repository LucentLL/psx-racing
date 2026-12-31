# yelopen.py TILES OUT.tsv : yellow line painted with open asphalt on BOTH sides (0.7 to 2.6 m left of it nothing but pavement or paint), every road of the profile, every half meter: a yellow line in a crossing or an opening. What the table says there stands beside it
import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']; import csv,numpy as np,lapview as V
from collections import defaultdict
g=V.tiles(); D=defaultdict(list)
for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_lanes/uc_profile41c/profile_c7.tsv'),delimiter='\t'):
    if r['yellow_x']: D[r['road']].append(r)
f=open(A[1],'w',newline='\n'); f.write('road\tfrom_m\tto_m\tft\tx\tz\ttable says open on %\tpieces\n'); tot=0
for k,v in D.items():
    if k.endswith(('>','<')): continue
    s=np.array([float(r['station_m']) for r in v]); Y=np.array([[float(r['yellow_x']),float(r['yellow_z'])] for r in v]); op=np.array([r['open_at_the_median']=='1' for r in v],float)
    u=np.arange(0,s[-1],.5); X=np.stack([np.interp(u,s,Y[:,j]) for j in(0,1)],-1); T=np.gradient(X,axis=0); T/=np.maximum(np.hypot(*T.T),1e-6)[:,None]; N=np.stack([-T[:,1],T[:,0]],-1); o=np.arange(-1.4,4.4,.1); G=X[None]+N[None]*o[:,None,None]; C=V.game(G,u,g).astype(int)
    y=(C[...,0]>200)&(C[...,2]<90)&(C[...,1]>120); p=(abs(C[...,0]-66)<6)&(abs(C[...,1]-66)<6)|y|(C.min(-1)>230); O=np.interp(u,s,op)>.5; b=np.zeros(len(u),bool)
    for q in range(len(u)):
        h=np.flatnonzero(y[:,q]&(o<1.41))
        if len(h): m=o[h.max()]; w=(o>=m+.7)&(o<=m+2.6); b[q]=p[w,q].all()
    i=0
    while i<len(u):
        if b[i]:
            j=i
            while j+1<len(u) and b[j+1:j+4].any(): j+=1
            if u[j]-u[i]>=1.5: r='%s\t%.0f\t%.0f\t%.0f\t%.0f\t%.0f\t%.0f\t%s'%(k,u[i],u[j],(u[j]-u[i]+.5)/.3048,*X[(i+j)//2],100*O[i:j+1].mean(),' '.join(sorted({r['piece'] for r in v if u[i]-2<=float(r['station_m'])<=u[j]+2}))); print(r,flush=True); f.write(r+'\n'); tot+=1
            i=j+1
        else: i+=1
print(tot,'yellow lines with open asphalt on both sides')
