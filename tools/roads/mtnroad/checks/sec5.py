# heights of laid land, laid pavement, drive strip and old ground on a grid: python main/sec5.py <dump> <st0> <st1> <v0> <v1> <step>
import sys; A=sys.argv[:]; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); import numpy as np,soup; from hw import S
G=soup.read(A[1]); s0,s1,v0,v1,h=map(float,A[2:7]); s=np.arange(s0,s1,h*2); v=np.arange(v0,v1,h); s_,v_=np.meshgrid(s,v,indexing='ij'); X=S.at(s_.ravel())+S.right(s_.ravel())*v_.ravel()[:,None]
def cls(k): return 'p' if k[0].startswith('SideRoad_W') and any(q in k[1] for q in('SideAsphalt','Gutter')) else 'l' if k[0].startswith('SideRoad_W') and 'Paint' not in k[1] else 'd' if k[0].startswith('SideRoad_') and 'Edge' not in k[0] else 'e' if k[0].startswith('SideRoad_') else 'g'
T={}
for c in 'pldeg':
    q=[t[soup.up(t)] for k,t in G.items() if cls(k)==c and 'Paint' not in k[1]]
    T[c]=soup.Top(np.concatenate(q)).at(X)[0].reshape(s_.shape) if q else np.full(s_.shape,-1e9)
b=max(T['p'].max(),T['l'].max()); M=np.stack([T[c] for c in 'pldeg']); j=M.argmax(0); m=M.max(0); base=np.median(m[m>-1e8]); print('      '+' '.join('%6.1f'%x for x in v),'  (inches over %.2f)'%base)
for i in range(len(s)): print('%6.0f '%s[i]+' '.join('%5.0f%s'%((m[i,q]-base)*39.4,'pldeg'[j[i,q]]) if m[i,q]>-1e8 else '     .' for q in range(len(v))))
