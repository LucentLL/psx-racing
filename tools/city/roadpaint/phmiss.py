# phmiss.py piece:a-b .. : asks for the fine photos (NC OneMap, 115 m squares) along these stretches that were never asked for; writes them behind ph/REQUESTS.txt, fetch.py gets them
import sys,re,os; AV=sys.argv[1:]; sys.argv=['x']; from street import *; import numpy as np
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); PH='C:/Users/mcgee/PSXWork/lanes145/paint/ph/'; RQ={}
for l in open(PH+'REQUESTS.txt'):
    m=re.match(r'U_(-?\d+)_(-?\d+)\t(\S+)\t',l)
    if m: RQ[(int(m[1]),int(m[2]))]=list(map(float,m[3].split(',')))
K=np.array(list(RQ)); B=np.array([[(v[0]+v[2])/2,(v[1]+v[3])/2] for v in RQ.values()]); H=np.array([[v[2]-v[0],v[3]-v[1]] for v in RQ.values()]).mean(0); A=np.c_[K,np.ones(len(K))]; fb=np.linalg.lstsq(A,B,rcond=None)[0]; print('worst deg',abs(A@fb-B).max()); W={}
for w0 in AV:
    i,ab=w0.split(':'); i=int(i); a,b=map(float,ab.split('-')); P=c.P[i]
    for s in np.arange(a,b+1,5.):
        q=at(P,[s])[0]; t=tan(P,s); n=np.array([-t[1],t[0]])
        for w in(-16,-8,0,8,16): p=q+n*w; W[(int(p[0]//115),int(p[1]//115))]=i
new=[k for k in W if k not in RQ]; print(len(W),'squares, new',len(new),new,'asked for but no file',[k for k in W if k in RQ and not os.path.exists(PH+'U_%d_%d.jpg'%k)])
with open(PH+'REQUESTS.txt','a') as f:
    for k in new: z=np.array([k[0],k[1],1])@fb; a,b=z-H/2; g,h=z+H/2; f.write('U_%d_%d\t%.8f,%.8f,%.8f,%.8f\t1920,1920\n'%(k[0],k[1],a,b,g,h))
