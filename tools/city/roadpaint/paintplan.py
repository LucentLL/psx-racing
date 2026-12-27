# paintplan.py : reads trace files (FORMAT.txt), smooths the lines, makes the painted polygons; draws them over the photo
# THE TRACE FILE. One item a line, positions u,v in meters of the frame named by the last "frame" line:
#   frame MC
#   Y2  u,v u,v ...      double solid yellow, the MIDDLE between its two lines
#   Y1  u,v u,v ...      one solid yellow line        YB  one broken yellow line
#   W1  u,v u,v ...      solid white line             WW  solid white line, clearly wider than the others
#   WB  u,v u,v ...      broken white lane line. First point = where a dash begins, last point = where a dash ends. Add  n=5  for the number of dashes
#   WD  u,v u,v ...      dotted line (short dashes: turn lane opening, through the crossing), first and last point and n= as for WB
#   SB  u,v u,v          stop bar, middle line from end to end                  add w=0.6 for its width in meters
#   CW  u,v u,v u,v u,v  crosswalk, its four corners in order round it (first two = one long side)     add style=ladder|bars|lines  n=<number of rungs>
#   AR  u,v dir=DEG kind=L|R|T|LT|RT|LR|LTR      arrow: its middle; dir = the way the CAR drives, degrees counted from +u toward +v
#   WO  u,v dir=DEG text=ONLY                    word
#   BK  u,v dir=DEG      bicycle symbol          BA  u,v dir=DEG   small arrow of a bicycle lane
# Points: a long line needs one point each 8 to 15 m, on a bend one each 4 to 6 m; read to 0.1 m.
# Add  hidden  at the end of a line that you carried on under a car, tree, shadow or cone, and split the line there.
# Worn but plainly the present marking: trace it whole. Old lines that shine through under newer ones: leave out, and name them in a # comment.
# What the photo does not show is not written down.
# 
# Beside the trace files:
#   zones.json   the frames and how far the traced paint reaches (head of tools/city/roadpaint/paintzones.py)
#   tracks.txt   the middle of every traffic lane, one a line, in DRIVING direction:  "MC P1: u,v u,v ..."  (frame, any name). A lane that opens starts where it is a full lane.
#                Lanes of a bicycle are left out. The game's cars drive on these middles; without the file they keep the lane model's places.
#   Stop bars (SB) are read a second time as the place where cars wait.
# From traces to the game's file (tools in the repo, tools/city/roadpaint; PAINT_ZONES = the folder of the traces):
#   py -3 plan_bytes.py charlotte_paintplan.bytes MC.txt LR.txt SB.txt      ->  Assets/PSXRacing/Resources, switch PSX_CITY_PAINTPLAN=1
# Extra words on a line: fix = kept exactly as traced; lam=N = how stiff the smooth curve is (30 usual, 2 on a tight bend); dashes=a:b,a:b = every dash from..to in meters along the line.
import sys,math,re
import numpy as np, paintzones as Z
FT=.3048
LINES={'Y2','Y1','YB','W1','WW','WB','WD'}
def parse(fn):
    fr=None; o=[]
    for ln,l in enumerate(open(fn,encoding='utf-8'),1):
        l=l.split('#')[0].strip()
        if not l: continue
        t=l.split(); k=t[0]
        if k=='frame': fr=t[1]; continue
        it=dict(kind=k,ln=ln,frame=fr,pts=[],hidden=False)
        for w in t[1:]:
            if w=='hidden': it['hidden']=True
            elif w=='fix': it['fix']=True
            elif '=' in w: a,b=w.split('=',1); it[a]=b
            else: it['pts'].append(tuple(map(float,w.split(','))))
        O,d,n=Z.frame(fr); it['xy']=np.array([O+d*u+n*v for u,v in it['pts']]); it['h0']=math.radians(Z.HD[fr]); o.append(it)
    return o
def smooth(P,step=1.,lam=None):
    """one smooth curve through the points (a cubic by arc length that may leave a point by some centimeters)"""
    P=np.asarray(P,float); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; n=max(1,int(round(s[-1]/step))); q=np.linspace(0,s[-1],n+1)
    if len(P)==2: return np.c_[np.interp(q,s,P[:,0]),np.interp(q,s,P[:,1])]
    from scipy.interpolate import make_smoothing_spline,CubicSpline
    if len(P)<5: return np.c_[CubicSpline(s,P[:,0],bc_type='natural')(q),CubicSpline(s,P[:,1],bc_type='natural')(q)]
    lam=float(LAM if lam is None else lam); return np.c_[make_smoothing_spline(s,P[:,0],lam=lam)(q),make_smoothing_spline(s,P[:,1],lam=lam)(q)]
LAM=30.
def normals(P):
    t=np.gradient(P,axis=0); t/=np.maximum(np.hypot(*t.T),1e-9)[:,None]; return np.c_[-t[:,1],t[:,0]]
def strip(P,half,off=0.):
    N=normals(P); a=P+N*(off+half); b=P+N*(off-half); return [np.array([a[i],a[i+1],b[i+1],b[i]]) for i in range(len(P)-1)]
def cut(P,a,b):
    s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=[a]+[x for x in s if a+.05<x<b-.05]+[b]; return np.c_[np.interp(q,s,P[:,0]),np.interp(q,s,P[:,1])]
# arrows: polygons in (along, left) with the tip direction +along, meters, middle at 0 (8 ft turn arrow, 10 ft through arrow of the FHWA drawings, simplified)
def arrow(kind):
    S=[]
    def shaft(a,b,w=.10): S.append([(a,-w),(b,-w),(b,w),(a,w)])
    if kind=='T': shaft(-1.45,.55); S.append([(.55,-.30),(1.45,0),(.55,.30)]); return S
    def turn(sg,dx=0.,dy=0.):
        c=[(-1.28,-.78),(-.75,-.78),(-.35,-.72),(-.02,-.56),(.22,-.3),(.35,0),(.38,.2)]; w=.15; P=np.array(c)+(dx,dy); N=normals(P)
        for i in range(len(P)-1): S.append([tuple((P[i]+N[i]*w)*(1,sg)),tuple((P[i+1]+N[i+1]*w)*(1,sg)),tuple((P[i+1]-N[i+1]*w)*(1,sg)),tuple((P[i]-N[i]*w)*(1,sg))])
        S.append([(-.62+dx,(.17+dy)*sg),(1.28+dx,(.17+dy)*sg),(.38+dx,(1.05+dy)*sg)])
    if len(kind)==1: turn(1 if kind=='L' else -1); return S
    # the double turn arrow of a junction with two streets on one side (South Tryon at Camden): one stem, two heads; as it lies on the photo
    if kind in ('LL','RR'):
        sg=1 if kind=='LL' else -1; w=.15
        for P in (np.array([(-2.1,-.50),(-.48,-.42),(.6,-.36),(1.05,-.27),(1.34,-.05),(1.39,.2),(1.36,.44)]),np.array([(-1.05,-.43),(-.72,-.27),(-.54,-.02),(-.5,.24)])):
            N=normals(P)
            for i in range(len(P)-1): S.append([tuple((P[i]+N[i]*w)*(1,sg)),tuple((P[i+1]+N[i+1]*w)*(1,sg)),tuple((P[i+1]-N[i+1]*w)*(1,sg)),tuple((P[i]-N[i]*w)*(1,sg))])
        return S+[[(.52,.52*sg),(2.16,.24*sg),(1.48,1.14*sg)],[(-1.32,.30*sg),(.27,.10*sg),(-.40,.92*sg)]]
    # a through arrow with one or two turning branches (12 ft), measured on South Tryon (12-26): heavy shaft 2 ft beside the middle, short branch, broad heads
    side=[x for x in kind if x in 'LR']; w0=-.6 if len(side)==1 else 0.
    for x in side:
        sg=1 if x=='L' else -1; w=.15; dw=0 if len(side)==1 else .6
        if 'T' in kind and x==side[0]: S+= [[(-1.8,(w0-w)*sg),(.65,(w0-w)*sg),(.65,(w0+w)*sg),(-1.8,(w0+w)*sg)],[(.65,(w0-.42)*sg),(1.8,w0*sg),(.65,(w0+.42)*sg)]]
        P=np.array([(-1.15,-.58),(-.75,-.45),(-.42,-.18),(-.2,.1),(-.1,.3)])+(0,dw); N=normals(P)
        for i in range(len(P)-1): S.append([tuple((P[i]+N[i]*w)*(1,sg)),tuple((P[i+1]+N[i+1]*w)*(1,sg)),tuple((P[i+1]-N[i+1]*w)*(1,sg)),tuple((P[i]-N[i]*w)*(1,sg))])
        S.append([(-.95,(.27+dw)*sg),(.75,(.27+dw)*sg),(-.1,(1.05+dw)*sg)])
    return S
GL={'O':[(0,0,1,0),(1,0,1,1),(1,1,0,1),(0,1,0,0)],'N':[(0,0,0,1),(0,1,1,0),(1,0,1,1)],'L':[(0,1,0,0),(0,0,1,0)],'Y':[(0,1,.5,.45),(1,1,.5,.45),(.5,.45,.5,0)]}
def polys(it):
    """[(color 'W'|'Y', polygon city m)]"""
    k=it['kind']; X=it['xy']; o=[]
    if k in LINES:
        P=smooth(X,.4 if 'lam' in it else 1.,it.get('lam')); c='Y' if k[0]=='Y' else 'W'; s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; L=s[-1]; h={'WW':4*FT/12*1.0}.get(k,2*FT/12*1.0)
        if k=='Y2': return [(c,q) for off in (.10,-.10) for q in strip(P,h,off)]
        if k in ('YB','WB','WD'):
            D,G=(10*FT,30*FT) if k!='WD' else (3*FT,9*FT)
            if 'dash' in it: D=float(it['dash'])
            if 'dashes' in it:
                for w in it['dashes'].split(','): p,q=map(float,w.split(':')); o+=[(c,z) for z in strip(cut(P,p,q),h*(1.5 if k=='WD' else 1))]
                return o
            n=int(it['n']) if 'n' in it else max(1,int(round((L+G)/(D+G)))); D=min(D,L/n); g=(L-n*D)/(n-1) if n>1 else 0
            if 'n' in it and n==1: D=L
            for i in range(n): a=i*(D+g); o+=[(c,q) for q in strip(cut(P,a,a+D),h*(1.5 if k=='WD' else 1))]
            return o
        return [(c,q) for q in strip(P,h)]
    if k=='SB': return [('W',q) for q in strip(X[:2],float(it.get('w',.6))/2)]
    if k=='CW':
        a,b,c,d=X[:4]; st=it.get('style','ladder'); w=.15*1.0; n=int(it.get('n',8))
        if st in('ladder','ladder2','lines'):
            for p,q,r in ((a,b,d),(d,c,a)): m=r-p; m=m/np.hypot(*m); o.append(('W',np.array([p,q,q+m*w*2,p+m*w*2])))
        if st!='lines':
            Lb=np.hypot(*(b-a)); F=[float(x)/Lb for x in it['rungs'].split(',')] if 'rungs' in it else [(i+.5)/n for i in range(n)]; e=(b-a)/Lb
            G=[float(x)/np.hypot(*(c-d)) for x in it['rungs2'].split(',')] if 'rungs2' in it else F      # rungs2: meters from corner d on the side d-c
            for f,g in zip(F,G):
                p=a+(b-a)*f; q=d+(c-d)*g
                for x in ((-.23,.23) if st=='ladder2' else (0,)): hw=.1 if st=='ladder2' else .3; o.append(('W',np.array([p+e*(x-hw),p+e*(x+hw),q+e*(x+hw),q+e*(x-hw)])))
        return o
    dr=math.radians(float(it.get('dir',0)))+it['h0']; u=np.array([math.cos(dr),math.sin(dr)]); v=np.array([-u[1],u[0]]); C=X[0]
    pl=lambda pts,sc=1.: np.array([C+u*(a*sc)+v*(b*sc) for a,b in pts])
    if k=='AR': return [('W',pl(p,float(it.get('size',1)))) for p in arrow(it['kind_'] if 'kind_' in it else it['kindA'])]
    if k=='BA': S=[[(-.9,-.07),(.2,-.07),(.2,.07),(-.9,.07)],[(.2,-.3),(.9,0),(.2,.3)]]; return [('W',pl(p)) for p in S]
    if k=='BK':
        def ring(cx,cy,r,n=12): return [[(cx+r*math.cos(i*2*math.pi/n),cy+r*math.sin(i*2*math.pi/n)),(cx+r*math.cos((i+1)*2*math.pi/n),cy+r*math.sin((i+1)*2*math.pi/n)),(cx+(r-.07)*math.cos((i+1)*2*math.pi/n),cy+(r-.07)*math.sin((i+1)*2*math.pi/n)),(cx+(r-.07)*math.cos(i*2*math.pi/n),cy+(r-.07)*math.sin(i*2*math.pi/n))] for i in range(n)]
        S=ring(-.45,-.5,.33)+ring(-.45,.5,.33)
        for a,b in (((-.45,-.5),(.2,-.25)),((.2,-.25),(.2,.3)),((.2,.3),(-.45,.5)),((-.45,0),(.2,-.25)),((-.45,0),(.2,.3)),((.2,.3),(.45,.35))): a=np.array(a);b=np.array(b); t=(b-a)/np.hypot(*(b-a)); m=np.array([-t[1],t[0]])*.04; S.append([tuple(a+m),tuple(b+m),tuple(b-m),tuple(a-m)])
        return [('W',pl(p)) for p in S]
    if k=='YT':   # a row of yield triangles from the first to the last, the tips toward the waiting car (dir = the way it drives)
        n=int(it.get('n',6)); return [('W',np.array([p-v*.26+u*.38,p-u*.38,p+v*.26+u*.38])) for p in (X[0]+(X[1]-X[0])*(i/(n-1)) for i in range(n))]
    if k=='GR': return []   # green surface of a bicycle lane: kept in the trace, the road material has no green yet
    if k=='WO':
        S=[]; tx=it.get('text','ONLY'); H=2.44; W=.42; gap=.14; tot=len(tx)*W+(len(tx)-1)*gap; x=tot/2
        for ch in tx:
            for a,b,c,d in GL[ch]:
                p=np.array([(b-.5)*H,x-a*W]); q=np.array([(d-.5)*H,x-c*W]); t=q-p; t=t/np.hypot(*t); m=np.array([-t[1],t[0]])*np.array([.12 if abs(t[1])>.5 else .06,.05]); S.append([tuple(p+m),tuple(q+m),tuple(q-m),tuple(p-m)])
            x-=W+gap
        return [('W',pl(p)) for p in S]
    raise SystemExit('unknown kind '+k)
COL={'Y2':(255,160,0),'Y1':(255,215,0),'YB':(255,240,120),'W1':(255,0,255),'WW':(255,0,160),'WB':(0,255,255),'WD':(0,140,255),'SB':(255,40,40),'CW':(60,255,60),'AR':(255,90,200),'WO':(255,90,200),'BK':(160,255,160),'BA':(160,255,160)}
def fix(items):
    for it in items:
        if it['kind']=='AR' and 'kindA' not in it: raise SystemExit('arrow without kind, line %d'%it['ln'])
    return items
def load(fn):
    """AR lines carry kind=...: renamed before parsing so that it does not overwrite the item's own kind"""
    import tempfile,os
    s=open(fn,encoding='utf-8').read().replace(' kind=',' kindA='); f=tempfile.NamedTemporaryFile('w',delete=False,suffix='.txt',encoding='utf-8'); f.write(s); f.close(); r=fix(parse(f.name)); os.unlink(f.name); return r
def draw(fn,zone,D,px,L,fill=150,only=None):
    O,d,n=Z.frame(zone)
    for it in load(fn):
        if only and it['kind'] not in only: continue
        c=COL[it['kind']]
        for col,q in polys(it):
            r=[px(float((p-O)@d),float((p-O)@n)) for p in q]; D.polygon(r,fill=c+((fill if not it['hidden'] else 70),))

def snap(fn,out,reach=.35):
    """moves the points of the lines onto the middle of the paint in the photo (at most reach m) and reports what the photo shows there: brightness over the asphalt beside it, width, yellowness"""
    from perp import prof
    o=[]; rep=[]; fr=None
    for ln,l in enumerate(open(fn,encoding='utf-8'),1):
        r=l.rstrip('\n'); t=r.split('#')[0].split()
        if t and t[0]=='frame': fr=t[1]
        if not t or t[0] not in LINES or 'hidden' in t or 'fix' in t: o.append(r); continue
        P=np.array([list(map(float,w.split(','))) for w in t[1:] if '=' not in w]); rest=[w for w in t[1:] if '=' in w]; k=t[0]; s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; Q=P.copy(); broken=k in('WB','WD','YB')
        for i in range(len(P)):
            h=(4. if k=='WB' else 1.9 if k=='WD' else 1.2); a,b=max(0,s[i]-h),min(s[-1],s[i]+h)
            if b-a<.4: continue
            A=np.array([np.interp(a,s,P[:,0]),np.interp(a,s,P[:,1])]); B=np.array([np.interp(b,s,P[:,0]),np.interp(b,s,P[:,1])])
            w,v=prof(fr,A,B,.95 if k!='Y2' else 1.1); br=v.mean(2)
            m=np.sort(br,0)[-max(3,int(len(br)*(.22 if broken else .8))):].mean(0) if broken else br.mean(0)
            lim=reach+(.12 if k=='Y2' else 0); I=np.abs(w)<=lim; bg=np.median(np.r_[m[w<-.6],m[w>.6]])
            pk=m[I].max()-bg
            if pk<14: rep.append((ln,k,i,'weak %.0f'%pk)); continue
            j=np.where(I)[0][m[I].argmax()]; lo=j; hi=j; half=bg+.5*pk
            while lo>0 and m[lo-1]>half: lo-=1
            while hi<len(m)-1 and m[hi+1]>half: hi+=1
            off=(w[lo]+w[hi])/2 if abs((w[lo]+w[hi])/2)<=lim else 0.; W=w[hi]-w[lo]; T=(B-A)/np.hypot(*(B-A)); Q[i]=P[i]+np.array([-T[1],T[0]])*off
            col=v.mean(0)[lo:hi+1].mean(0); ye=(col[0]-col[2])/col.mean(); rep.append((ln,k,i,'off %.2f width %.2f yellow %.2f peak %.0f'%(off,W,ye,pk)))
        o.append(' '.join([k+' ']+['%.2f,%.2f'%tuple(q) for q in Q]+rest)+(' #'+r.split('#',1)[1] if '#' in r else ''))
    open(out,'w',encoding='utf-8').write('\n'.join(o)+'\n')
    return rep
def dashes(fn,out):
    """finds the dashes of every broken line along its smoothed path in the photo; missing ones (car, shadow) are filled in from the spacing; writes dashes=from:to,... (meters along the path)"""
    from perp import prof
    o=[]; rep=[]; fr=None
    for ln,l in enumerate(open(fn,encoding='utf-8'),1):
        r=l.rstrip('\n'); t=r.split('#')[0].split()
        if t and t[0]=='frame': fr=t[1]
        if not t or t[0] not in('WB','WD','YB') or 'hidden' in t or 'fix' in t: o.append(r); continue
        X=np.array([list(map(float,w.split(','))) for w in t[1:] if '=' not in w]); k=t[0]; P=smooth(X); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; e=2.5 if k=='WB' else .8
        T0=(P[0]-P[1])/np.hypot(*(P[0]-P[1])); T1=(P[-1]-P[-2])/np.hypot(*(P[-1]-P[-2])); PP=np.vstack([P[0]+T0*e,P,P[-1]+T1*e]); ss=np.r_[-e,s,s[-1]+e]; B=[];S=[]
        for i in range(len(PP)-1):
            w,v=prof(fr,PP[i],PP[i+1],.8,k=20); b=v.mean(2); S+=list(np.linspace(ss[i],ss[i+1],len(b),endpoint=False)); B+=list(np.maximum(b[:,np.abs(w)<=.13].mean(1)-np.median(b[:,np.abs(w)>.45],1),-20))
        S=np.array(S); B=np.array(B); B=np.convolve(np.pad(B,3,'edge'),np.ones(7)/7,'valid'); n0=int([w for w in t if w.startswith('n=')][0][2:]) if any(w.startswith('n=') for w in t) else 0
        hi=np.sort(B)[-max(5,len(B)//(12 if k=='WB' else 8)):].mean(); on=B>.45*hi; R=[]; i=0
        while i<len(on):
            if on[i]:
                j=i
                while j+1<len(on) and on[j+1]: j+=1
                R.append([S[i],S[j]]); i=j+1
            else: i+=1
        lo,up=(2.2,4.6) if k!='WD' else (.35,1.9); G=[r_ for r_ in R if lo<=r_[1]-r_[0]<=up]
        if len(G)<2 and n0!=1: rep.append((ln,k,'no dashes found',len(R))); o.append(r); continue
        L=float(np.median([b-a for a,b in G])) if G else s[-1]; m=np.array([(a+b)/2 for a,b in G]); own={float((a+b)/2):(b-a if b-a>.8*L else L) for a,b in G}; d=np.diff(m); per=float(np.median(d[d<np.median(d)*1.5])) if len(d) else 0
        F=[]
        for i,x in enumerate(m):
            F.append((x,0))
            if i+1<len(m):
                q=int(round((m[i+1]-x)/per)); F+=[(x+(m[i+1]-x)*j/q,1) for j in range(1,q)]
        F=[f for f in F if f[0]>-e and f[0]<s[-1]+e]
        # fewer than read by eye: go on with the same spacing as long as the middle of the next dash still lies on the traced path
        while F and per and len(F)<n0 and F[0][0]-per>0: F.insert(0,(F[0][0]-per,1))
        while F and per and len(F)<n0 and F[-1][0]+per<s[-1]: F.append((F[-1][0]+per,1))
        if not F: rep.append((ln,k,'no dashes found',len(R))); o.append(r); continue
        # one path as long as the dashes reach
        a0=min(0,F[0][0]-L/2); a1=max(s[-1],F[-1][0]+L/2); Y=X.copy(); Y[0]=X[0]+T0*(-a0); Y[-1]=X[-1]+T1*(a1-s[-1])
        rest=[w for w in t[1:] if '=' in w and not w.startswith(('n=','dashes='))]
        rep.append((ln,k,'dashes %d (asked %d), filled in %d, length %.2f, spacing %.2f'%(len(F),n0,sum(f[1] for f in F),L,per)))
        o.append(' '.join([k+' ']+['%.2f,%.2f'%tuple(q) for q in Y]+rest+['n=%d'%len(F),'dashes='+','.join('%.2f:%.2f'%(max(0,x-own.get(float(x),L)/2-a0),x+own.get(float(x),L)/2-a0) for x,_ in F)]))
    open(out,'w',encoding='utf-8').write('\n'.join(o)+'\n'); return rep
if __name__=='__main__':
    if sys.argv[1]=='snap':
        for r in snap(sys.argv[2],sys.argv[3]): print(*r)
    if sys.argv[1]=='dashes':
        for r in dashes(sys.argv[2],sys.argv[3]): print(*r)
