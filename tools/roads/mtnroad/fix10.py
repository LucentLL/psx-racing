exec(open('fix9.py',encoding='utf-8').read())
r=open('regions.py',encoding='utf-8').read()
a="LINES=[(c,w,da,clipline(p)) for c,w,da,p in LINES]\n"
r=sub(r,a,a+'''def ease(c,w,da,p):      # at the two ends the yellow pair runs into the lap's own pair: its middle on the race line, along it
    if c!='y': return (c,w,da,p)
    q=M(p); ss=np.arange(S0-3,S1+3,.05); T=S.at(ss)
    for e,mid,ln in ((S0,.085,15.),(S1,.555,9.)):
        if min(np.hypot(*(q[0]-S.at(e))),np.hypot(*(q[-1]-S.at(e))))>1.5: continue
        l=LineString(q); q=np.array([l.interpolate(x).coords[0] for x in np.linspace(0,l.length,max(2,int(l.length/.75)+1))])
        i=np.array([int(np.hypot(*(T-x).T).argmin()) for x in q]); st=ss[i]; R=np.array([S.right(float(x)) for x in st]); v=((q-T[i])*R).sum(1); a_=np.abs(st-e); k=np.clip(1-a_/ln,0,1); near=a_<ln
        k0=np.abs(st-e).argmin(); half=v[k0]-mid
        if e>S1-1:      # the photo's line crosses the race line here: a smooth curve from 9 m before to the ring, there on it and along it
            o=v-half; j=np.abs(a_-ln).argmin() if near.sum()<len(a_) else a_.argmax(); L_=max(a_[j],.1); o0=o[j]; n_=np.argsort(np.abs(a_-(L_-1.5)))[0]; sl=(o[n_]-o0)/max(a_[j]-a_[n_],.1); t=np.clip(1-a_/L_,0,1); h=(2*t**3-3*t**2+1)*o0+(t**3-2*t**2+t)*L_*sl; v2=np.where(a_<=L_,h+half,v)
        else: v2=v-mid*k*k*(3-2*k)
        q=q+R*(v2-v)[:,None]
    return (c,w,da,q+SH)
LINES=[ease(*l) for l in LINES]
''')
open('regions.py','w',encoding='utf-8').write(r)
m=open('mesh.py',encoding='utf-8').read(); i=m.index("LAWN=HARDW.buffer"); j=m.index("\n",i)
m=m[:j]+"\nfrom clear_brock import OPENG\ndef _sv(q): q=[(a[0]+(b[0]-a[0])*t,a[1]+(b[1]-a[1])*t) for a,b in zip(q,q[1:]+q[:1]) for t in np.linspace(0,1,max(2,int(abs(b[0]-a[0])/6)+1))[:-1]]; return Polygon([S.at(s)+S.right(s)*v for s,v in q]).buffer(0)\nCLEAR=unary_union([_sv(q) for q in OPENG]); LAWN=LAWN.union(CLEAR.buffer(1.0)).buffer(1.5).buffer(-1.5).simplify(0.3)     # the open ground of the photo is grass, inside the piece's own land"+m[j:]
open('mesh.py','w',encoding='utf-8').write(m)
o=open('out.py',encoding='utf-8').read()
o=sub(o,"J['fences']=FN","J['clear']=[{'p':[round(float(x),1) for x in np.array(g.exterior.simplify(.3).coords)[:-1].ravel()]} for g in getattr(CLEAR,'geoms',[CLEAR])]\nJ['fences']=FN")
if 'import *' not in o.split("J['clear']")[0] and 'CLEAR' not in o.split("J['clear']")[0]: o='from mesh import CLEAR\n'+o
open('out.py','w',encoding='utf-8').write(o)
