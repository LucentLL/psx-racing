# cutfile.py FILE FRAME A B : in one frame, lines end at A and B, dashes, arrows and bars beyond are dropped
import sys,re; f,fr,a,b=sys.argv[1],sys.argv[2],float(sys.argv[3]),float(sys.argv[4]); T=open(f,encoding='utf-8').read().rstrip('\n').split('\n'); out=[]; on=False
def lerp(P,u):
    for p,q in zip(P,P[1:]):
        if (p[0]-u)*(q[0]-u)<=0 and p[0]!=q[0]: t=(u-p[0])/(q[0]-p[0]); return [u,p[1]+t*(q[1]-p[1])]
for l in T:
    t=l.split()
    if t and t[0]=='frame': on=t[1]==fr
    if not on or not t or l[0]=='#' or t[0]=='frame': out.append(l); continue
    P=[list(map(float,m)) for m in re.findall(r'(?<![\w=.:])(-?\d+\.?\d*),(-?\d+\.?\d*)(?![\d:])',l.split('#')[0].split(' n=')[0].split('style')[0].split('dashes')[0])]
    us=[p[0] for p in P]
    if max(us)<=b+.01 and min(us)>=a-.01: out.append(l); continue
    if t[0] in ('Y1','Y2','W1','WW'):
        if min(us)>b or max(us)<a: print('drop',l[:80]); continue
        Q=[p for p in P if a<=p[0]<=b]
        if min(us)<a: Q=[lerp(P,a)]+Q if P[0][0]<P[-1][0] else Q+[lerp(P,a)]
        if max(us)>b: Q=Q+[lerp(P,b)] if P[0][0]<P[-1][0] else [lerp(P,b)]+Q
        rest=l[l.rfind('%.2f'%P[-1][1])+len('%.2f'%P[-1][1]):]; out.append(t[0]+'  '+' '.join('%.2f,%.2f'%tuple(q) for q in Q)+rest)
    elif t[0] in ('WB','YB','WD'):
        m=re.search(r'dashes=(\S+)',l); u0,u1=P[0][0],P[-1][0]; s=1 if u1>u0 else -1; L=abs(u1-u0); D=[tuple(map(float,x.split(':'))) for x in m[1].split(',')]
        K=[d for d in D if a-.6<=min(u0+s*d[0],u0+s*d[1]) and max(u0+s*d[0],u0+s*d[1])<=b+.6]
        if not K: print('drop',l[:80]); continue
        x0,x1=u0+s*K[0][0],u0+s*K[-1][1]; Q=[[x0,(lerp(P,x0) or P[0])[1]]]+[p for p in P if min(x0,x1)+.5<p[0]<max(x0,x1)-.5]+[[x1,(lerp(P,x1) or P[-1])[1]]]; o=K[0][0]
        out.append(t[0]+'  '+' '.join('%.2f,%.2f'%tuple(q) for q in Q)+' n=%d dashes='%len(K)+','.join('%.2f:%.2f'%(d[0]-o,d[1]-o) for d in K)+(' '+l[l.index('#'):] if '#' in l else ''))
    else:
        c=sum(us)/len(us)
        if a-1<=c<=b+1: out.append(l)
        else: print('drop',l[:80])
open(f,'w',encoding='utf-8').write('\n'.join(out)+'\n')
