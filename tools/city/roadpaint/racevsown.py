# racevsown.py RACE7.txt : the finished race reading against my own older reading of the same meters (rd10 without race7), number of lanes per direction, only rows with grade S or S1
import sys,glob,collections; F=sys.argv[1]; sys.argv=['x']; import streetnum as S
c=S.city(); g=glob.glob; S.glob.glob=lambda p:[f for f in g(p) if 'race7' not in f]
R=S.load([F]); ids=sorted(R); M=S.mine(c,ids); K=collections.Counter(); D=[]
S.glob.glob=lambda p:[F]; N=S.mine(c,ids); G={i:[next((r[3] for r in R[i] if r[0]<=m+.5<=r[1]),'') for m in range(len(N[i]))] for i in ids}
for i in ids:
    w=c.L[i]/len(N[i]); st=[]
    for m,(a,b) in enumerate(zip(M[i],N[i])):
        for k in (0,1)[:1 if c.E[i]['oneway'] else 2]:
            x,y=a[k],b[k]
            if y is None or y=='X' or G[i][m] not in('S','S1'): continue
            K['judged']+=w
            if x is None: K['never read by me']+=w
            elif x=='X': K['crossing with me']+=w
            elif sum(x)==sum(y): K['same number']+=w; K['same number, turn lanes otherwise']+=w*(x!=y)
            else: K['other number']+=w; D.append((i,k,m,x,y))
print({k:round(v) for k,v in K.items()}); r=[]
for i,k,m,x,y in sorted(D):
    if r and r[-1][0]==i and r[-1][1]==k and r[-1][3]==m-1 and r[-1][4:]==[x,y]: r[-1][3]=m
    else: r.append([i,k,m,m,x,y])
for q in r:
    if q[3]-q[2]>=8: print(q[0],c.E[q[0]]['name'][:22],'with' if q[1]==0 else 'against',q[2],q[3]+1,'mine',q[4],'race',q[5])
