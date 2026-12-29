# lat.py <file.json> <stage> <from> <to> <step> <lat0> <lat1> <dlat> : heights of everything laid across the road, against the lap's own height, with the material's first letter; second number = survey
import json,sys,numpy as np; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); import soup
from stages import *
f,sg,a,b,h=sys.argv[1],sys.argv[2],*map(float,sys.argv[3:6]); l0,l1,dl=map(float,sys.argv[6:9]); d=json.load(open(f)); st=Stage(sg); P=st.P; c0=P[int((a+b)/8)]; R=(b-a)/2+max(abs(l0),abs(l1))+15; S=[]
for p in d['parts']:
    if p['m'] in('white','yellow'): continue
    v=np.array(p['v'],float).reshape(-1,3); q=v[np.array(p['t']).reshape(-1,3)]; q=q[np.hypot(*(q.mean(1)[:,[0,2]]-c0).T)<R]
    if len(q): S.append((p['m'],soup.Top(q)))
O=np.arange(l0,l1+.01,dl); print('      ',' '.join('%5d'%o for o in O))
for m in np.arange(a,b+.1,h):
    k=m/4; i=int(k); f_=k-i; c=P[i]*(1-f_)+P[i+1]*f_; t=P[i+1]-P[i]; t/=np.hypot(*t); X=c+np.array([t[1],-t[0]])*O[:,None]; y0=st.y[i]*(1-f_)+st.y[i+1]*f_; Y=np.array([s.at(X)[0] for _,s in S]); j=Y.argmax(0); y=Y.max(0); print('%6d'%m,' '.join('%s%4.1f'%(S[j[n]][0][0],y[n]-y0) if y[n]>-1e8 else '  .  ' for n in range(len(O))))
