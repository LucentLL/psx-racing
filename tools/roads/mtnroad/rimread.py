import sys,numpy as np,collections,re
from edgecheck import where
R=[]
for l in open(sys.argv[1]):
    q=l.split(); R.append((q[0],float(q[1]),float(q[2]),float(q[3]),q[4],float(q[5]),q[6],float(q[7]),q[8]))
IN=.0254; mine=lambda n:n.startswith('SideRoad_W')
print(len(R),'places; nothing drawn inside at',sum(r[4]=='NOTHING' for r in R),'outside at',sum(r[6]=='NOTHING' for r in R))
bad=[(i,(r[3]-r[5])/IN) for i,r in enumerate(R) if r[3]-r[5]>2*IN]
print('open by more than 2 in:',len(bad),'places = about %.0f m of outline'%(len(bad)*.2377))
print(collections.Counter((re.sub(r'W-?\d+','W',R[i][4]),re.sub(r'[-\d]+','N',R[i][6])) for i,_ in bad).most_common(20))
g=[]
for i,h in bad:
    if g and R[g[-1][-1][0]][0]==R[i][0] and i-g[-1][-1][0]<=8: g[-1].append((i,h))
    else: g.append([(i,h)])
out=[]
for q in g:
    a=[R[i] for i,_ in q]; m=a[len(a)//2]; s,l=where(m[1],m[2]); out.append((max(h for _,h in q),s,l,len(q)*.2377,q,collections.Counter(re.sub(r'W-?\d+_?','W_',x[4]) for x in a).most_common(2),collections.Counter(re.sub(r'(GroundN)[-_\d]+',r'\1',x[6]) for x in a).most_common(3),m))
out.sort(key=lambda x:x[1])
for o in out: print('%5d m %+6.1f m: %5.1f m long, up to %5.1f in, %s over %s  ring %s at %.1f %.1f'%(o[1],o[2],o[3],o[0],dict(o[5]),dict(o[6]),o[7][0],o[7][1],o[7][2]))
print(len(out),'stretches')
