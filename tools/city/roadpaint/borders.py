# borders.py ROADS_MODULE WAYS TODAYDIR [OUT.tsv] : every place where a road with a new profile meets a road as it is today. A border may only lie where lane count, lane place and median agree (LIMIT below), or where a full taper has brought them together.
# per border: road, start|end, the piece behind it, crossing between them (metres), lanes here | there, shift of the lanes, of the left edge (median) and of the right edge in feet, taper used | needed in feet, verdict. Exit code 1 when a border fails.
import sys; AV=sys.argv; sys.argv=['x']; sys.path[:0]=['.']
import importlib,collections,numpy as np,roadline as RL,isl,street as St
FT=.3048; LIMIT=2.0*FT; EDGE=4.0*FT
def ahead(r,c,end):   # the piece the traffic of this roadway comes from | goes on into: straightest at the node, not a ramp unless the road is one
    ch=r.ch[-1 if end else 0]; e=c.E[ch[0]]; n=e['b'] if ch[1]==bool(end) else e['a']; own={i for i,_ in r.ch}; k=len(r.g)-1 if end else 0; T=r.B.T[k]*(1 if end else -1); link=c.E[ch[0]]['link']; o=[]
    for d in c.E:
        i=d['i']
        if i in own or n not in(d['a'],d['b']) or len(c.P[i])<2: continue
        f=d['a']==n; 
        if d['oneway'] and f!=bool(end): continue
        P=np.array(c.P[i],float)[:,:2]; P=P if f else P[::-1]; K=RL.cum(P); h=RL.at(P,K,np.array([min(20.,K[-1])]))[0]-P[0]; h=h/max(1e-6,np.hypot(*h)); o.append((float(h@T)-(.3 if d['link'] and not link else 0),i,f))
    o=[q for q in o if q[0]>.6]; return (max(o)[1:],n) if o else (None,n)
class Today:
    def __init__(s,ways,today,c):
        s.c=c; s.L=collections.defaultdict(list); s.l=St.Lanes(today+'charlotte_laneplan_read.bytes')
        s.R={}
        for q in St.rules(s.l)[0]:
            if q[3]==28 and (q[4],q[5])!=(0.,0.): s.R.setdefault(q[0],[]).append((q[1],q[2],q[4],q[5]))
        for ty,k,_,P in isl.ways(ways):
            if ty=='L': s.L[k[0],k[1]].append(np.array(P,float)[:,:2])
    def _shut(s,i,fw,end,E):   # lanes that are closed at this end of the piece today do not count
        x=1. if (end==fw) else s.c.L[i]-1.; n0,n1=0,0
        for cnt,side,a,b in s.R.get(i,()):
            if a<=x<=b and b-a>2: n0=max(n0,cnt) if side==0 else n0; n1=max(n1,cnt) if side==1 else n1
        return n0,n1
    def shut(s,i,fw,end,E):
        n0,n1=s._shut(i,fw,end,E); z=s.L.get((i,1),[])+s.L.get((i,0),[]) if s.c.E[i]['oneway'] else E
        return E[n0:len(E)-n1] if s.c.E[i]['oneway'] and n0+n1<len(E) else E
def cross(P,p,t,nn):   # where line P passes the line through p square to t -> (metres to the left, metres beside the end of P)
    u=(P-p)@t; v=(P-p)@nn; k=np.flatnonzero((u[:-1]<=0)!=(u[1:]<=0))
    if len(k): j=k[np.abs(v[k]).argmin()]; return float(v[j]+(v[j+1]-v[j])*(-u[j])/(u[j+1]-u[j]))
    return None
def inner(nm,r,end,O):   # this end lies on another new roadway (a ramp or turn roadway): its lane against the nearest lane there
    g=len(r.g)-2 if end else 1; o=[]
    for x,y in [(x[g],y[g]) for z,x,y in r.band if np.isfinite(x[g]) and z.kind=='T']:
        p=r.B.M[g]+r.B.N[g]*(x+y)/2
        for k,q in O.items():
            if q is r: continue
            j=int(np.hypot(*(q.B.M-p).T).argmin()); v=float((p-q.B.M[j])@q.B.N[j]); u=float((p-q.B.M[j])@q.B.T[j])
            if abs(u)<3 and q.B.T[j]@r.B.T[g]>.9: o+=[(abs((a[j]+b[j])/2-v),k,(a[j]+b[j])/2-v) for z,a,b in q.band if np.isfinite(a[j])]
    return min(o) if o else None
def border(nm,r,end,c,TD,O={}):
    z=inner(nm,r,end,O)
    if z and z[0]<3: return dict(road=nm,end='end' if end else 'start',piece='on '+z[1],step_ft=round(z[2]/FT,1),verdict='ok' if z[0]<LIMIT else 'FAILS: lanes step %.1f ft'%(z[2]/FT))
    a,n=ahead(r,c,end)
    if a is None: return (nm,'end' if end else 'start','-','the road ends here')
    i,f=a; d=1 if f==bool(end) else -1; lanes=TD.L.get((i,1),[])+TD.L.get((i,0),[]) if c.E[i]['oneway'] else TD.L.get((i,1 if f==bool(end) else 0),[])
    J=[q for q in r.J if (q[1]>len(r.g)-4 if end else q[0]<4)]; jl=(J[0][1]-J[0][0]) if J else 0.
    g=(int(max(0,J[0][0]-3)) if J else len(r.g)-3) if end else (int(min(len(r.g)-1,J[0][1]+3)) if J else 2); T,N,M=r.B.T[g],r.B.N[g],r.B.M[g]
    my=sorted([float((x[g]+y[g])/2) for z,x,y in r.band if np.isfinite(x[g]) and z.kind=='T'],reverse=True)
    if not lanes: return (nm,'end' if end else 'start',i,'no lanes of today known')
    # the neighbor's lanes: 3 m behind its own stop bar | first metre, seen along the direction the street has halfway between
    E=[(P[0] if (end==1) else P[-1]) for P in lanes]; far=float(np.median([(e-M)@T for e in E])); q0=M+T*far; s=3. if end else -3.; W=[]; 
    P=np.array(c.P[i],float)[:,:2]; 
    h=np.median([ (P_[min(3,len(P_)-1)]-P_[0]) if end else (P_[-1]-P_[-min(4,len(P_))]) for P_ in lanes],axis=0); h=h/max(1e-6,np.hypot(*h)); m=(h+T)/np.hypot(*(h+T)); mn=np.array([-m[1],m[0]]); ang=float(np.degrees(np.arccos(np.clip(h@T,-1,1))))
    E=TD.shut(i,f==bool(end),bool(end),E); E=sorted(E,key=lambda e:-float((e-M)@mn)); A=[M+N*y0 for y0 in my]; hn=np.array([-h[1],h[0]]); (t0,n0_,t1,n1_)=(T,N,h,hn) if end else (h,hn,T,N); sg=1. if t0[0]*t1[1]-t0[1]*t1[0]>0 else -1.
    def off(p,e):   # sideways step from lane end p to lane beginning e: one steady bend between the two directions is none, what a second bend back would need is the step
        if not J: return float((e-p)@mn)
        a_,b_=(p,e) if end else (e,p); y1,y2=float((b_-a_)@n0_),float((a_-b_)@n1_); q=min(sg*y1,sg*y2); return 0. if q>=0 else (y1 if sg*y1<=sg*y2 else -y2)
    k=min(len(A),len(E)); o=[(np.mean([off(A[u+z],E[v+z]) for z in range(k)]),u,v) for u in range(len(A)-k+1) for v in range(len(E)-k+1)] if k else []; sh,u,v=min(o,key=lambda q:abs(q[0])) if o else (np.nan,0,0)
    lf=len(E) and off(A[0],E[0]); rt=len(E) and off(A[-1],E[-1]); d_l,d_r=v-u,(len(E)-v)-(len(A)-u); jo=getattr(r,'jo',{}).get(end); mph=r.mph or 35.; need=lambda m:abs(m)*(mph if mph>=45 else mph**2/60)
    # every line: left yellow or lane line, lane lines, right edge line, then both curbs: mine at the border, the neighbor's (its lanes' borders and the pavement edges of its record), the step in feet
    w=r.w; ml=[y+w/2 for y in my]+([my[-1]-w/2] if my else []); wn=float(np.median(np.abs(np.diff([float((e-M)@mn) for e in E])))) if len(E)>1 else w; C_=[off(M+N*(A_@N-M@N),e_) for A_,e_ in zip(A[u:u+k],E[v:v+k])] if k else []
    ln=[round((q)/FT,1) for q in C_]; Lk=r.c.L[i] if hasattr(r.c,'L') else c.L[i]; K_=TD.l.get(i,Lk); at0=(f==bool(end))==bool(end); row=K_[1 if at0 else -2]; fw=1 if f==bool(end) else -1; Pn=np.array(c.P[i],float)[:,:2]; pe=Pn[0] if at0 else Pn[-1]; tn=(Pn[1]-Pn[0] if at0 else Pn[-1]-Pn[-2]); tn=tn/np.hypot(*tn); nn_=np.array([-tn[1],tn[0]]); cu=[pe+nn_*row[1],pe-nn_*abs(row[2])]; cu=cu if fw==1 else cu[::-1]
    ce=[float('nan')]*2 if not c.E[i]['oneway'] or not np.isfinite(row[1:3]).all() else [round(off(M+N*float(y_[g]),q_)/FT,1) for y_,q_ in zip((r.EL,r.ER),cu)]
    bad=[]
    if abs(sh)>(LIMIT if J else 1.*FT): bad.append('lanes step %.1f ft'%(sh/FT))
    if not J and (d_l or d_r): bad.append('%+d lane(s) at the left, %+d at the right without a taper'%(d_l,d_r))
    if J and ((end and len(E)<len(A)) or (not end and len(E)<len(A))): bad.append('%d lanes run into %d'%((len(A),len(E)) if end else (len(E),len(A))))
    if jo and jo[0]!='crossing' and abs(jo[0])>.3 and jo[3]<.95*need(jo[0]): bad.append('taper %.0f ft of %.0f ft'%(jo[3]/FT,need(jo[0])/FT))
    return dict(road=nm,end='end' if end else 'start',piece=i,name=(c.E[i]['name'] or 'ramp'),x=round(float(M[0])),z=round(float(M[1])),gap=round(abs(far)),crossing=bool(J),here=len(my),there=len(E),step_ft=round(sh/FT,1),lines_ft=','.join('%+.1f'%q for q in ln),curbs_ft='%+.1f,%+.1f'%tuple(ce),bend=round(ang),taper='%.1f ft over %.0f ft'%(jo[0]/FT,jo[3]/FT) if jo and jo[0]!='crossing' else '-',verdict='FAILS: '+', '.join(bad) if bad else 'ok')
if __name__=='__main__':
    m=importlib.import_module(AV[1]); O,c,_=m.final()
    if getattr(m,'CITY',None): c=St.City(m.CITY); c.L=[float(St.cum(np.array(p)[:,:2])[-1]) if len(p)>1 else 0. for p in c.P]   # the build's street file
    TD=Today(AV[2],AV[3],c); R=[border(nm,r,e,c,TD,O) for nm,r in O.items() for e in(0,1)]
    for q in R: print('BORDER',' '.join('%s=%s'%z for z in q.items()) if isinstance(q,dict) else q)
