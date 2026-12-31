# uc/raceroad.py DATA TILES TRACK.json [CHECKPOINTS.json] : is a race file good for its street file? every street number exists, the chain joins end to end, length and gates fit, and the line runs on asphalt all round (every 3 m; 1 = asphalt or paint is the top sheet)
import sys,json,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,streetfile as F; from ccy import lay
D,T,J=sys.argv[1:4]; k=F.Kit(D); r=json.load(open(J))['route']; E,X=r['edges'],r['dirs']; bad=[e for e in E if not 0<=e<len(k.E)]; print(len(E),'streets, numbers that do not exist:',bad); n=len(E); L=0; pts=[]
for i,(e,d) in enumerate(zip(E,X)):
    g,h=E[(i+1)%n],X[(i+1)%n]
    if (i+1<n or r['loop']) and k.E[e][1 if d>0 else 0]!=k.E[g][0 if h>0 else 1]: print('BREAK between',e,g)
    P=np.asarray(k.P[e],float); c=F.cum(P); L+=c[-1]; q=np.arange(0,c[-1],3.); q=q if d>0 else q[::-1]; pts+=[(e,s,*F.at(P,s)) for s in q]
print('length %.1f m, file %.1f'%(L,r['lengthM'])); off=[]
for i in range(0,len(pts),12):
    b=pts[i:i+12]; m=np.mean([p[2:] for p in b],0); Q,C,K,_,_,_=seat.scene([T],m[0],m[1],40); K=np.array(K)
    for e,s,x,z in b:
        l=lay(Q,K,x,z)
        if not l or l[-1][1] not in(1,10): off.append((e,round(s),round(x),round(z),l[-1][1] if l else None))
print(len(pts),'places looked at, not on asphalt:',len(off)); print(off[:60])
if len(sys.argv)>4:
    j=json.load(open(sys.argv[4])); S=set(E)
    for c in j['chains']:
        for g in c['cps']:
            p=F.at(k.P[g['e']],g['s']); d=np.hypot(p[0]-g['x'],p[1]-g['z']); 
            if g['e'] not in S or d>.05 or any(q['e'] not in S for q in g['spans']): print('GATE WRONG',g['name'],g['e'],d)
        print(c['dir'],len(c['cps']),'gates checked')
