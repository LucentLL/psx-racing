# ray.py <json> name x y [name x y ...]: what a pixel (thousandths of the width, same scale down) of cam_<name>.png shows
import sys,re,json,numpy as np
from soup import read,up,Top
G=read('ground_b12.txt'); GR=Top(np.concatenate([v[up(v)] for k,v in G.items() if k[0].startswith('GroundN')])); wp=np.array(json.load(open('wp.json')))
T=[];K=[]
for k,v in G.items():
    if re.match(r'GroundN|SideRoad_\d|Road',k[0]): T.append(v); K+=[k[0]]*len(v)
d=json.load(open(sys.argv[1]))
for p in d['parts']:
    if p['m'] in('white','yellow','ramp') or not p['t']: continue
    v=np.array(p['v'],float).reshape(-1,3).copy()
    if p['w']: w=np.array(p['w']); y,_=GR.at(v[:,[0,2]]); m=(w>0)&(y>-1e8); v[m,1]+=(y[m]-.07-v[m,1])*w[m]
    t=np.array(p['t']).reshape(-1,3); T.append(v[t]); K+=['MINE_'+p['m']]*len(t)
T=np.concatenate(T); K=np.array(K)
def At(st,v,h):
    u=st/4; i=int(u); a,b=wp[i],wp[i+1]; q=b-a; q=q*[1,0,1]; q/=np.linalg.norm(q); return a+(b-a)*(u-i)+np.array([q[2],0,-q[0]])*v+[0,h,0]
C={}
for l in open('cams_mouths.txt'):
    f=l.split(); C[f[0]]=[float(x) for x in f[1:]]
a=sys.argv[2:]
for n,x,y in zip(a[::3],a[1::3],a[2::3]):
    c=C[n]; e=At(*c[:3]); f=At(*c[3:6])-e; f/=np.linalg.norm(f); r=np.cross([0,1,0],f); r/=np.linalg.norm(r); u=np.cross(f,r); W,H=1916,1027; k=np.tan(np.radians(c[6]/2)); px=float(x)*W/1000; py=float(y)*W/1000
    D=f+r*((px-W/2)/(H/2)*k)-u*((py-H/2)/(H/2)*k); near=np.hypot(*(T.mean(1)[:,[0,2]]-e[[0,2]]).T)<120; Q=T[near]; KK=K[near]
    e1=Q[:,1]-Q[:,0]; e2=Q[:,2]-Q[:,0]; h=np.cross(D,e2); A=(e1*h).sum(1); ok=np.abs(A)>1e-12; g=1/np.where(ok,A,1); s=e-Q[:,0]; uu=g*(s*h).sum(1); q=np.cross(s,e1); vv=g*(q*D).sum(1); t=g*(q*e2).sum(1); hit=ok&(uu>=0)&(vv>=0)&(uu+vv<=1)&(t>.05); ii=np.nonzero(hit)[0]; ii=ii[np.argsort(t[ii])][:5]
    print(n,x,y); 
    for i in ii: nn=np.cross(e1[i],e2[i]); nn/=np.linalg.norm(nn)+1e-12; P=e+D*t[i]; print('    %5.1f m %-18s %s side, normal %s at %.2f %.2f %.2f'%(t[i],KK[i],'front' if nn@D<0 else 'BACK',nn.round(2),*P))
