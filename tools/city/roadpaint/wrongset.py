# wrongset.py PLAN NEWPLAN : new sets of PLAN (against lp40_k) whose number of lanes is not the one of NEWPLAN (built from the readings as they stand now)
import sys; from street import *; sys.path.insert(0,"D:/Claude Code/wt/lanes1224/tools/city"); from lanes_census import PROFILES
A,B,K=[Lanes(f) for f in(sys.argv[1],sys.argv[2],'lp40_k.bytes')]; c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes')
n=lambda L,i:(PROFILES[L.r[i][0]][2],None if L.r[i][1]==255 or len(L.r[i])<2 else PROFILES[L.r[i][1]][2]) if len(L.r[i]) and L.r[i][0]<len(PROFILES) else (PROFILES[c.E[i]['prof']][2],None)
o=[]
for i in range(len(A.r)):
    if A.r[i]==K.r[i]: continue
    a,b,k=n(A,i),n(B,i),n(K,i)
    if a!=b: o.append((i,c.E[i]['name'],round(float(cum(c.P[i])[-1])),'plan',a,'read now',b,'before',k))
for z in o: print(*z)
print(len(o),'of',sum(A.r[i]!=K.r[i] for i in range(len(A.r)))); print(' '.join(str(z[0]) for z in o))
