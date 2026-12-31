# slip.py : ramps, slip lanes and turn roadways as profiles of their own (12-30, version 4.1). One lane; both its lines read on the photo from the host road's lane to the street it ends at (rd10/slip.json, readings are not in the repo).
# Until 4.1 these pieces were painted by the game's own rules, one lane around the map's line: between the end of the host's lane and their first line there was a gap or a step (five places of the University City lap)
import json,numpy as np,profile as PF,roadline as RL,street as St
class One:   # one lane from end to end, whatever the map's count says
    def __init__(s,n,j=None): s.n,s.j=n,j or {}   # j = {piece: metres before the crossing it ends in}
    def piece(s,i): return [(0,1,0)]*s.n if i not in s.j else [(0,1,0) if q<s.j[i] else 'J' for q in range(s.n)],[None]*s.n
def dense(X,h=.5):   # a calm curve through the points read
    from scipy.interpolate import Akima1DInterpolator as AK   # (a monotone curve per axis bulged by 3 ft beside a straight line with points 20 m apart)
    X=np.array(X,float); k=np.r_[True,np.hypot(*np.diff(X,axis=0).T)>.3]; X=X[k]; s=RL.cum(X); g=np.linspace(0,s[-1],max(3,int(s[-1]/h)+1)); return np.c_[AK(s,X[:,0])(g),AK(s,X[:,1])(g)] if len(X)>4 else np.c_[np.interp(g,s,X[:,0]),np.interp(g,s,X[:,1])]
def make(O,c,cut,CT,q,rds,lns,P,side,stat,w):
    i=q['piece']; ids=q.get('pieces',[i]); Pi=np.concatenate([np.array(CT.P[k],float)[:,:2] for k in ids]); Pi=Pi[np.r_[True,np.hypot(*np.diff(Pi,axis=0).T)>.05]]; host=O[q['host']] if 'host' in q else None
    def pt(f,a,b):
        if f=='h': y=np.full(len(host.g),float(b)); X=host.xy(y); return np.array([np.interp(a,host.g,X[:,0]),np.interp(a,host.g,X[:,1])])
        p=St.at(Pi,[a])[0]; t=np.array(St.tan(Pi,a)); return p+np.array([-t[1],t[0]])*b
    R=[pt(*z) for z in q['R']]; L=[pt(*z) for z in q['L']]; out=q.get('way')
    hx=lambda y,at:host.xy(y)[at]
    if out:
        n=CT.ab[i][0 if out=='out' else 1]; nd=next(a for e,a,b in cut[q['host']] if CT.ab[e][0]==n); j=int(nd)-2 if out=='out' else int(nd)+2
        if q.get('taper'): R0=hx(host.lo2+.02,int(nd)); L0=None
        else: b=min((b for b in host.band if b[0].side=='R' and np.isfinite(b[1][j])),key=lambda b:b[2][j]); R0,L0=hx(b[2] if q.get('edge') else host.ER+.45,j),hx(b[1],j)   # no edge line on the photo: the curb goes on
        if out=='out': R=[R0]+R; L=([L0] if L0 is not None else [])+L
        else: R=R+[R0]; L=L+[L0]
        def fill(a,b_):   # between the end of the host's lane and the first place read the line goes on straight beside the host's: a curve through two places 15 m apart bulged by 3 ft
            (s0_,y0_),(s1_,y1_)=host.sy(a),host.sy(b_); m=int(abs(s1_-s0_)//4); f=lambda s_:np.array([np.interp(s_,host.g,host.B.M[:,k_]+np.interp(s_,[min(s0_,s1_),max(s0_,s1_)],[y0_,y1_] if s0_<s1_ else [y1_,y0_])*host.B.N[:,k_]) for k_ in(0,1)]); return [f(s0_+(s1_-s0_)*u) for u in np.arange(1,m)/max(1,m)]
        if out=='out': R=R[:1]+fill(R[0],R[1])+R[1:]; L=L[:1]+(fill(L[0],L[1]) if L0 is not None else [])+L[1:]
        else: R=R[:-1]+fill(R[-2],R[-1])+R[-1:]; L=L[:-1]+fill(L[-2],L[-1])+L[-1:]
    elif q.get('ends'): (R0,L0),(R1,L1)=q['ends']; R=[R0]+R+[R1]; L=[L0]+L+[L1]
    Rd=dense(R); Q=side(Rd,w/2)
    if out!='in' and np.hypot(*(Q[-1]-Pi[-1]))>1.5 and q.get('host'): Q=np.r_[Q,[Pi[-1]]] if (Pi[-1]-Q[-1])@(Q[-1]-Q[-4])>0 else Q
    if out=='in' and np.hypot(*(Q[0]-Pi[0]))>1.5: Q=np.r_[[Pi[0]],Q] if (Q[0]-Pi[0])@(Q[3]-Q[0])>0 else Q
    P2=P.copy(); sQ=RL.cum(Q); k_=[0]+[int(np.hypot(*(Q-CT.N[CT.ab[z][1]]).T).argmin()) for z in ids[:-1]]+[len(Q)-1]
    for z,k0,k1 in zip(ids,k_,k_[1:]): P2[z]=Q[k0:k1+1]
    js={ids[-1]:max(1,int(sQ[-1]-sQ[k_[-2]]-(sQ[-1]-sQ[int(np.hypot(*(Q-pt(*q['bar'])).T).argmin())])))} if 'bar' in q else None   # a ramp that ends at a stop bar: what lies behind it is the crossing
    r=PF.Road(c,[(z,True) for z in ids],P2,One(int(sQ[-1])+2,js),lns,25.,q['name'],wl=25.,trace=Rd[::4],w=w)
    tab=lambda X:(lambda z:[z[k] for k in range(len(z)) if k==0 or z[k][0]>max(v[0] for v in z[:k])+.2])([tuple(map(float,r.sy(p))) for p in dense(X,1.)])
    def ext(t):   # from end to end of the roadway: where nothing is read the last place goes on
        o=[(0.,t[0][1])]+[(a,b) for a,b in t if .4<a<r.L-.4]+[(float(r.L),t[-1][1])]; return [z for k,z in enumerate(o) if k==0 or z[0]>o[k-1][0]+.05]
    tR,tL=tab(R),tab(L)
    if q.get('taper'):   # an exit that leaves out of the edge line: its left line begins at the gore, before it the lane is as wide as usual
        a0=tL[0][0]; tL=[(a,b+w+(tL[0][1]-np.interp(a0,*zip(*tR))-w)*a/a0) for a,b in tR if a<a0-3]+tL
    r.rgt=[ext(tR)] if 'OWN_R' not in q else [[(float(u),float(v)) for u,v in q['OWN_R']]]; r.yel=[ext(tL)] if 'OWN_L' not in q else [[(float(u),float(v)) for u,v in q['OWN_L']]];   # OWN_R | OWN_L = read in the road's own frame (tmp/roadview.py)
    r.edge=bool(q['edge']) if 'edge' in q else True; r.shR=.6 if r.edge else .45
    sa=lambda f,a,b=0.:float(r.sy(pt(f,a,b))[0]); e0=float(r.sy(L[-1])[0]) if 'lend' not in q else sa(*q['lend']); e1=float(r.sy(R[-1])[0]) if 'rend' not in q else sa(*q['rend'])
    if out=='out':
        g=sa('h',q['gore'],float(host.lo2[int(q['gore'])])); r.gore=g; hz=next((z for z in host.slots if z.side=='R' and z.kind=='R' and z.c0==z.c1 and getattr(z,'ex',0)==i),None); ns=sa(*q['nose']) if 'nose' in q else e0
        if q.get('taper'): host.extra.setdefault(q['host'],[]).append(([tuple(host.xy(host.lo2+.05)[k]) for k in range(int(nd)+2,int(q['gore'])+1,3)],'w',2))   # the edge line goes on as dots beside the opening of the exit
        if hz is not None: hz.eo=q['gore']-hz.c1
        else: host.eoff=tuple(host.eoff)+((nd,q['gore']),)
        r.wh=((g if q.get('taper') else 0,ns if q['yellow'] else e0,0),); r.wh+=((e0,r.L+1,2),) if q.get('dots') else (); r.blank=((0,g-1),) if q.get('taper') else (); r.noy=not q['yellow']; r.eoff=((e1,r.L+1),) if not q['yellow'] else ()
        if 'wh' in q: r.wh=tuple((max(0.,sa('p',a_)) if a_ else 0.,sa('p',b_),st_) for a_,b_,st_ in q['wh'])   # its left line as the photo has it: dots beside the through lane, solid from the gore, none on the crosswalk
    elif out=='in':
        t=sa('h',q['tip'],-3.3); r.wh=((float(r.sy(L[0])[0]),t,0),(t,r.L+1,2)); r.noy=True; r.eoff=((0,float(r.sy(R[0])[0])),)
    if out and r.edge: gh=float(host.lo2[j]-host.ER[j])-r.shR; r.xr=-gh*(PF.ease((30.-r.g)/30.) if out=='out' else PF.ease((r.g-(r.L-30.))/30.))   # the paved shoulder runs over from the host's to the ramp's
    r.own_arrows=[sa(*z) for z in q.get('arrows',())]
    r.is_slip=True; r.at_host=(q['host'],out,nd) if out else None
    if 'through' in q: r.tmix=q['through']   # the arrow of the through lane at the bar, read on the photo
    if 'off' in q: r.eoff=tuple(r.eoff)+(tuple(sa(*z) for z in q['off']),)   # no edge line where a slip road leaves
    if 'left' in q:   # a second lane that opens at the left
        o0,o1=(sa(*z) for z in q['left']); fin=r.finish
        def finish(): fin(); r.slots.append(PF.Slot('L',-1,o0,o1,*([float(r.J[0][0]) if r.J else float(r.L)]*2),'L')); r.bands()
        r.finish=finish
    r.finish(); O[q['name']]=r; cut[q['name']]=[(z,float(a),float(e)) for z,a,e in zip(ids,r.s0,r.s0[1:])]; return r
class Two(One):   # two through lanes from end to end
    def piece(s,i): return [(0,2,0)]*s.n,[None]*s.n
def twin(O,c,cut,CT,q,rds,lns,P,w):   # a roadway of two lanes that runs on two turn lanes of its host first and leaves it behind the stop bar (the right turn from Tryon Street to University City Boulevard, 12-30): the map's line crosses the whole street, the cars keep the two lanes. The host paints the lines as far as the bar; behind it only what q['paint'] names
    i=q['piece']; Pi=np.array(CT.P[i],float)[:,:2]; host=O[q['host']]; a,b=q['on']; z=next(z for z in host.band if z[0].side=='R' and z[0].k==q['k'] and z[0].o0-1<=a and z[0].c0>=b-1); X=host.xy(z[2]); M=[X[k] for k in range(int(a),int(b)+1,4)]
    pt=lambda s,y:(lambda t:St.at(Pi,[s])[0]+np.array([-t[1],t[0]])*y)(np.array(St.tan(Pi,s))); M+=[pt(*v) for v in q['mid']]; Q=dense(M); P2=P.copy(); P2[i]=Q
    r=PF.Road(c,[(i,True)],P2,Two(int(RL.cum(Q)[-1])+2),lns,25.,q['name'],wl=25.,trace=Q[::4],w=w); r.edge=False; r.shR=.45; r.noy=True; r.eoff=((0,r.L+1),); r.is_slip=True
    r.r0=r.r0-r.w   # the line followed is the one BETWEEN the two lanes, not the one at their right
    sa=lambda s,y=0.:float(r.sy(pt(s,y))[0]); PF.Road.own.setdefault(q['name'],{})['noline']=[[0,r.L+1]]; PF.Road.own[q['name']]['extra']=[[[[sa(u,v),float(r.sy(pt(u,v))[1])] for u,v in p],'w',ds] for p,ds in q.get('paint',())]
    r.finish(); O[q['name']]=r; cut[q['name']]=[(i,float(r.s0[0]),float(r.s0[1]))]; return r
