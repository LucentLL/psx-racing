# uc/legs.py DATA PLAN.json TODAY_TILES OUT.json [SHARED.json] : the side legs at the SIGNALS of a traced road belong to the trace: pavement from the survey out to 250 ft past the crosswalk (or the end of the turn lanes, uc/ow117/legs_turn.json {"name side": meters}),
# then over to the old street within 100 ft more. OUT = per leg the pieces and where the row is forced (al2.py), its line, the run-over; SHARED = the same for MEDIANS and LANES, with today's cross section at the end.  Order: al1, legs, alisl, al2, al3
import sys,os,json,numpy as np
OUT_M=76.2; EASE=30.5
def cum(P): return np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]
def at(P,t): d=cum(P); return np.c_[np.interp(t,d,P[:,0]),np.interp(t,d,P[:,1])]
def frame(P,t): t=np.atleast_1d(np.asarray(t,float)); u=at(P,np.minimum(t+3,cum(P)[-1]))-at(P,np.maximum(t-3,0)); u/=np.hypot(*u.T)[:,None]+1e-9; return at(P,t),np.c_[-u[:,1],u[:,0]]
def on(P,q,most=1e9):   # (distance along the leg, distance to its left) of points
    q=np.asarray(q,float).reshape(-1,2); S=np.arange(0,cum(P)[-1]+.01,.5); M,N=frame(P,S); i=np.array([int(np.argmin(((M-p)**2).sum(1))) for p in q]); T=np.c_[N[:,1],-N[:,0]]; d=q-M[i]; return S[i]+(d*T[i]).sum(1),(d*N[i]).sum(1)
ease=lambda u:np.clip(u,0,1)**2*(3-2*np.clip(u,0,1))
def shifted(leg,q):   # points run over to the old street: nothing before 'from', all of it at 'to'. ctrl = [[distance left of the line, shift to the left there], ..]: the two curbs, and the median's two edges where both have one; between them it goes over evenly
    q=np.asarray(q,float).reshape(-1,2); P=np.array(leg['P']); t,y=on(P,q); K=sorted(leg['ctrl']); w=ease((t-leg['from'])/(leg['to']-leg['from']))*(abs(y)<26)*(t<leg['to']+3); _,N=frame(P,t); return q+N*(w*np.interp(y,[k[0] for k in K],[k[1] for k in K]))[:,None]
def section(top,P,t):   # what lies across the leg at t: [[from, to, kind], ..], left of the line +
    P=np.array(P); p,n=frame(P,min(t,cum(P)[-1]-.5)); Y=np.arange(-24,24.05,.1); K=[(top(*(p[0]+n[0]*y)) or (0,'.'))[1] for y in Y]; r=[]; i=0
    while i<len(Y):
        j=i
        while j+1<len(Y) and K[j+1]==K[i]: j+=1
        r.append([round(float(Y[i]),1),round(float(Y[j]),1),{'a':'asphalt','c':'concrete','g':'grass'}.get(K[i],'other')]); i=j+1
    return [x for x in r if x[1]-x[0]>.15]
if __name__=='__main__':
    A=sys.argv; D,PF,TODAY,OUT=A[1:5]; os.environ['OWEND']='4300'; import ow as _o; os.environ['JRINGS']=_o.WD+'al_isl.json'; os.environ['JMAP']=D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'; sys.path[:0]=['uc','.']; import ow; MAIN=ow.MAIN; MB=ow.MB
    sys.argv=['x',TODAY,'uc/ow117/drives.json']; exec(open('uc/mouthgap.py').read().split('bad=0')[0]); sys.argv=[A[0]]; import solve as S; S.FAR=290.; PLN=json.load(open(PF)); C=json.load(open(MB+'crossings.json')); TURN=json.load(open(ow.WD+'legs_turn.json')) if os.path.exists(ow.WD+'legs_turn.json') else {}; EZ=json.load(open(ow.WD+'legs_ease.json')) if os.path.exists(ow.WD+'legs_ease.json') else {}   # (al2.py: a leg that has to go over more than 5 ft gets 20 ft of way per foot, 200 ft at most)
    nm=lambda e:str(e['name'] or ''); two=lambda r:np.array([r['p0'],r['p1']],float); B=[]
    for r in C['stop_bars']:
        q=ow.sy(two(r))
        if np.isfinite(q).all() and abs(q[0,0]-q[1,0])<5 and abs(q[0,1]-q[1,1])>2.5 and q[:,1].min()>ow.BAR[0] and q[:,1].max()<ow.BAR[1]: B.append(float(q[:,0].mean()))
    B.sort(); SIG=[]
    for s in B:
        if SIG and s-SIG[-1][-1]<75: SIG[-1].append(s)
        else: SIG.append([s])
    SKIP=[q['piece'] for q in json.load(open(ow.WD+'photo_lanes.json'))] if os.path.exists(ow.WD+'photo_lanes.json') else []   # (an alley at a signal is no leg)
    SKIP+=json.load(open(ow.WD+'legs_skip.json')) if os.path.exists(ow.WD+'legs_skip.json') else []   # (a side street within 150 ft of a light that has none of its own: East Palmer Street beside Carson)
    SIG=[float(np.mean(x)) for x in SIG]; print('signals at stations',[round(x) for x in SIG]); LEGS=[]
    def cross(P):   # the crosswalk over this leg, else its stop bar
        for K in('crosswalks','stop_bars'):
            o=[]
            for r in C[K]:
                q=two(r); t,y=on(P,q.mean(0)[None]); v=(q[1]-q[0])/np.hypot(*(q[1]-q[0])); _,n=frame(P,t)
                if 4<t[0]<60 and abs(y[0])<15 and abs(float(v@n[0]))>.8 and np.hypot(*(at(P,t)[0]+n[0]*y[0]-q.mean(0)))<1: o.append(float(t[0]))
            if o: return min(o)
        return None
    for q in PLN:
        hv=set(q['nodes'])
        for m in q['nodes']:
            sm=float(ow.sy([S.N[m]])[0,0]); g=min((abs(sm-c),c) for c in SIG) if SIG else (99,0)
            if not g[0]<45 or len(S.NE[m])<3: continue
            for ei in S.NE[m]:
                e=S.E[ei]; w=S.walk(m,ei)
                if nm(e).startswith(MAIN) or e['link'] or w['at'] in hv or w['d'][-1]<12 or ei in SKIP: continue
                P=np.asarray(w['P'],float); c=cross(P); side='N' if ow.sy(at(P,min(20.,w['d'][-1])))[0,1]>ow.HALF else 'S'; key='%s %s'%(nm(e),side); need=(c if c is not None else 20.)+max(OUT_M,TURN.get(key,0))+EZ.get('%s %d'%(key,m),EASE); add=[]; F={}; base=0.; n0,ej=m,ei
                while True:
                    L=float(w['d'][-1])
                    if need<=base+L-2: F[ej]=need-base if len(S.NE[w['at']])<2 or need-base<=L-30 else max(L-30,need-base-EASE*.5); break   # (the next crossing needs its own corner: with 20 ft left the game drops the whole surface, Tryon at 28th)
                    if w['end']!='junction' or w['at'] in hv or w['at'] in add:
                        F[ej]=max(5.,L-2.); room=L-28. if len(S.NE[w['at']])<2 else 0.   # (a dead end needs its last 90 ft for the turnaround: with less the game drops both and builds the crossing its old way, Executive Center Drive)
                        if room>(c or 12)+8-base: F[ej]=min(F[ej],room)
                        need=base+F[ej]; break
                    o=w['at']; add.append(o); u=w['P'][-1]-w['P'][-2]; u=u/np.hypot(*u); best=[]
                    for j in S.NE[o]:
                        if j==w['ids'][-1]: continue
                        f=S.E[j]; p=np.asarray(f['pts'] if f['a']==o else f['pts'][::-1],float); v=p[1]-p[0]; v=v/np.hypot(*v); k=float(u@v)
                        if k>.75 and not f['link']: best.append((nm(f)!=nm(e),-k,j))
                    if not best: add.pop(); F[ej]=max(5.,L-2.); need=base+F[ej]; break
                    base+=L; ej=min(best)[2]; w=S.walk(o,ej); P=np.vstack([P,np.asarray(w['P'],float)[1:]])
                LEGS.append(dict(name=nm(e),side=side,station=round(g[1],1),node=int(m),first=int(ei),last=int(ej),nodes=[int(x) for x in add],force={str(int(k)):float(v) for k,v in F.items()},cross=c,row=need,oneway=bool(e['oneway']),P=[[round(float(a),2),round(float(b),2)] for a,b in P]))
    # today's cross section where the leg ends: the asphalt's edges and what lies between them
    for l in LEGS:
        l['today']=section(top,l['P'],l['row']); l['to']=round(l['row'],2); l['ease']=EZ.get('%s %s %d'%(l['name'],l['side'],l['node']),EASE); l['from']=round(max((l['cross'] or 20)+15,l['row']-l['ease']),2)
        print('%-26s %s at %5.0f  crosswalk %s, survey to %.0f, old street from %.0f m, nodes %s, pieces %s%s'%(l['name'],l['side'],l['station'],l['cross'] and round(l['cross'],1),l['from'],l['to'],l['nodes'],list(l['force']),', one way' if l['oneway'] else ''))
    json.dump(LEGS,open(OUT,'w'))
    if len(A)>5: json.dump([{k:l[k] for k in('name','side','station','oneway','cross','from','to','P','today')} for l in LEGS],open(A[5],'w'),indent=0)
