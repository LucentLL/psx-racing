# uc/pushed.py DATA PROFILE TILES : at every plain joint of the lap (two streets, no crossing) the asphalt's outer edge in the tiles against the lane plan's: where the program pushes the road out (m)
import sys; a=sys.argv[:]; sys.argv=a[:3]; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']
exec(open('uc/jointstep.py',encoding='utf-8').read().split("if __name__")[0]); import seat; from ccy import lay
def edge(p,u,far):
    Q,C,K,_,_,_=seat.scene([a[3]],p[0],p[1],20); K=np.array(K); o=[]
    for sg,f in((1,far[0]),(-1,far[1])):
        q=max(0,f-1.5)
        while q<18:
            l=lay(Q,K,*(p+np.array([-u[1],u[0]])*sg*(q+.05)))
            if not l or l[-1][1] not in(1,10): break
            q+=.05
        o.append(q)
    return o
TL={tuple(map(int,l.split(','))) for l in open('t/list103.txt') if l.strip()}
PR={e for _,e in S}; at_={}
for e,r in enumerate(k.E):
    for q in r[:2]: at_.setdefault(q,[]).append(e)
out=[]; n=0; J={}
for q,E in at_.items():
    if len(E)!=2 or (int(k.N[q][0]//256),int(k.N[q][1]//256)) not in TL: continue
    for e in E:
        if e not in PR or rec(e) is None: continue
        P=np.asarray(k.P[e],float); L=F.cum(P)[-1]; r=rec(e); s0=1. if k.E[e][0]==q else L-1.; p=np.array(F.at(P,s0)); u=np.subtract(F.at(P,min(s0+1,L)),F.at(P,max(s0-1,0))); u/=np.hypot(*u); w=r[0] if k.E[e][0]==q else r[-1]; n+=1
        x=edge(p,u,w[:2])
        st=k.E[e][0]==q; J.setdefault(q,[]).append((e,x if st else x[::-1],(w[0],w[1]) if st else (w[1],w[0]),p,u if st else -u))
        for i,nm in enumerate('LR'):
            pt=p+np.array([-u[1],u[0]])*(1-2*i)*x[i]; out.append((round(float(x[i]-w[i]),2),e,k.names[k.E[e][2]][:22],nm,'start' if s0<2 else 'end',int(pt[0]),int(pt[1])))
T=[]
for q,l in J.items():
    if len(l)!=2: continue
    (e,x,w,p,u),(f,y,v,_,_)=l
    for i in(0,1):
        d=x[i]-y[1-i]; pl=w[i]-v[1-i]
        if abs(d)>.25: pt=p+np.array([-u[1],u[0]])*(1-2*i)*min(x[i],y[1-i]); T.append((round(float(abs(d)),2),round(float(abs(pl)),2),e,f,k.names[k.E[e][2]][:24],int(pt[0]),int(pt[1])))
T.sort(reverse=True); print(n,'ends looked at; notches over 0.25 m at a joint:',len(T),'(jump in the tiles, jump in the plan, streets, place)'); [print(*t) for t in T]
