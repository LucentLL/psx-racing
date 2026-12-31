# uc/set10d.py DATA OUTLINES_IN SET_OUT : right curb rows of 2263 at its start never inside LANES' lane edge (12-30, LANES point 3): rows s 6 to 14 m = lane edge + 0.15 m where they lay closer
import sys,os,struct,shutil,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F,olblock as O; from olsplit import split
D,I,S=sys.argv[1:4]; k=F.Kit(D); x,v=k.lrec(k.lane['laneplan_read'][0][2263],k.L(2263))[1]; b=open(I,'rb').read(); h,B,rest=O.read(I); C=split(b)[2]; R=[list(q) for q in C[2263]]
for q in R:
    e=float(np.interp(q[0],x,v[:,1]))/100+.15
    if q[0]<=14 and q[2]<e: print('s %.1f right %.2f -> %.2f weight %.2f'%(q[0],q[2],e,q[4])); q[2]=e
C[2263]=[tuple(q) for q in R]; r=b'CURB'+struct.pack('<i',len(C))+b''.join(struct.pack('<2i',e,len(C[e]))+b''.join(struct.pack('<5f',*map(float,q)) for q in C[e]) for e in sorted(C)); assert rest[:4]==b'CURB' and len(r)==len(rest),(len(r),len(rest))
os.makedirs(S,exist_ok=True); [shutil.copy(os.path.dirname(I)+'/'+f,S) for f in os.listdir(os.path.dirname(I)) if os.path.isfile(os.path.dirname(I)+'/'+f)]; n=b[:len(b)-len(rest)]+r; open(S+'/charlotte_outlines.bytes','wb').write(n); print(sum(p!=q for p,q in zip(n,b)),'bytes differ of',len(b)); C2=split(n)[2]; print('only 2263 differs',[e for e in C2 if C2[e]!=split(b)[2][e]])
# second: the left end of 15300's row in outline 3462 goes out to LANES' new left lane edge (6.08 -> 6.55 m, 1.5 ft), so that no step stands at the median there
f=S+'/charlotte_outlines.bytes'; h,B,rest=O.read(f); o=[q for q in B if q['own']==3462][0]; j=[i for i,a in enumerate(o['arms']) if a[0]==15300][0]; a=list(o['arms'][j]); P=k.P[15300]; from streetfile import at
p=np.array(at(P,a[2])); u=np.array(at(P,a[2]+1))-np.array(at(P,a[2]-1)); u/=np.hypot(*u); n=p+np.array([-u[1],u[0]])*6.55; r=[i for i,q in enumerate(o['ring']) if np.hypot(q[0]-a[4][0],q[1]-a[4][1])<1e-3]; assert len(r)==1; print('row end',a[4],'->',n)
o['ring'][r[0]]=a[4]=tuple(map(float,n)); o['arms'][j]=type(o['arms'][j])(a); O.write(f,h,B,rest,len(k.E),len(k.N)); from shapely.geometry import Polygon
h2,B2,r2=O.read(f); o2=[q for q in B2 if q['own']==3462][0]; G=Polygon(o2['ring']); print(len(B2),'outlines, ring valid',G.is_valid,'ccw',G.exterior.is_ccw,'curb rows as before',r2==rest,'other outlines the same',all(x==y for x,y in zip(B2,O.read(I)[1]) if x['own']!=3462)); assert G.is_valid
