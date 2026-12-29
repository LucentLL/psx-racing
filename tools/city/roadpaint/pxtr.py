# pxtr.py IN.px : traces read as pixels off the sheets of strips.py -> trace files of paint/b1 (FORMAT.txt) and tracks.txt lines
# IN: "sheet ZONE u|v FROM MID HALF K" (as strips.py was called, 70 m a row) then items: KIND x,y x,y ... words; dir= is meant on the picture (0 right, 90 up); "TRK name x,y ..." a car lane's middle in driving direction;
# "PT x0,y0 x1,y1 n=N len=D" = N marks between parking places from the first to the last one: a bar of D m toward the curb (+ up on the picture, - down) with a cross piece of 1 m at the lane's end (x,y = that end)
import sys,re,os,json; PZ=os.environ['PAINT_ZONES']; ZJ=json.load(open(PZ+'/zones.json')); out={}; trk={}; S=None; cur={}
def add(t):
    f=ZJ[S[0]]['file']; o=out.setdefault(f,[]); trk.setdefault(f,[])
    if cur.get(f)!=S[0]: o.append('frame '+S[0]); cur[f]=S[0]
    o.append(t)
def uv(p):
    z,ax,s0,mid,half,k,y0=S; x,y=map(float,p.split(','))
    if s0 is None: return (x,y)
    y-=y0; H=int(2*half*k); r=int(y//(H+8)); y-=r*(H+8); s=s0+70*r+x/k; t=(H/2-y)/k
    return (s,mid+t) if ax=='u' else (mid-t,s)
f=lambda p:'%.2f,%.2f'%p
for ln,l in enumerate(open(sys.argv[1]),1):
    c=l.split('#',1); note=c[1].strip() if len(c)>1 else ''; w=c[0].split()
    if not w:
        if note and S: add('# '+note)
        continue
    if w[0]=='sheet' and w[2]=='m': S=(w[1],'u',None,0,0,1,0); continue   # points given in the zone's own meters
    if w[0]=='sheet': S=(w[1],w[2],*map(float,w[3:7]),float(w[7]) if len(w)>7 else 0.); continue
    P=[uv(p) for p in w[1:] if re.fullmatch(r'-?[\d.]+,-?[\d.]+',p)]; W=[p for p in w[1:] if not re.fullmatch(r'-?[\d.]+,-?[\d.]+',p)]
    W=['dir=%g'%((float(q[4:])+(0 if S[1]=='u' else 90))%360) if q.startswith('dir=') else q for q in W]
    if w[0]=='TRK': trk.setdefault(ZJ[S[0]]['file'],[]).append('%s %s: '%(S[0],W[0])+' '.join('%.1f,%.1f'%p for p in P)); continue
    if w[0]=='PT':   # arm=L|R : a corner mark, its cross piece to one side only (on the picture)
        n=int(([q for q in W if q[:2]=='n='] or ['n=1'])[0][2:]); D=float(([q for q in W if q[:4]=='len='] or ['len=0.8'])[0][4:]); arm=([q[4:] for q in W if q[:4]=='arm='] or ['B'])[0]; a,b=P[0],P[-1]
        for i in range(n):
            t=i/max(1,n-1); p=(a[0]+(b[0]-a[0])*t,a[1]+(b[1]-a[1])*t); up=(0,1) if S[1]=='u' else (-1,0); al=(1,0) if S[1]=='u' else (0,1); e0=.5 if arm=='B' else .7 if arm=='L' else 0; e1=.5 if arm=='B' else .7 if arm=='R' else 0
            add('W1  %s %s fix'%(f(p),f((p[0]+up[0]*D,p[1]+up[1]*D)))); add('W1  %s %s fix'%(f((p[0]-al[0]*e0,p[1]-al[1]*e0)),f((p[0]+al[0]*e1,p[1]+al[1]*e1))))
        continue
    if w[0]=='SH':   # sharrow: the point is the tip of its first chevron; two chevrons, then the bicycle, 3.2 m in all; dir = the way the cars drive
        import math; q=dict(x.split('=') for x in W); a=math.radians(float(q['dir'])); c,s_=math.cos(a),math.sin(a); g=lambda x,y:(P[0][0]+x*c-y*s_,P[0][1]+x*s_+y*c)
        for x in (0,-.75): add('W1  %s %s fix'%(f(g(x-.75,.5)),f(g(x,0)))); add('W1  %s %s fix'%(f(g(x,0)),f(g(x-.75,-.5))))
        add('BK  %s dir=%s'%(f(g(-2.35,0)),q['dir'])); continue
    if w[0]=='SB': assert len(P)==2,'a stop bar has two ends: line %d'%ln
    if w[0]=='CW':   # bars=x1:x1',x2:x2' = the middle of each double bar on the first long side and on the opposite one, in pixels along the picture's longer direction of that side
        br=[q[5:] for q in W if q.startswith('bars=')]
        if br:
            import math; C=[tuple(map(float,q.split(','))) for q in w[1:5]]; a,b,c_,d_=C; ax=0 if abs(b[0]-a[0])>abs(b[1]-a[1]) else 1; g=[tuple(map(float,(q if ':' in q else q+':'+q).split(':'))) for q in br[0].split(',')]
            La=math.dist(P[0],P[1]); Lb=math.dist(P[3],P[2]); W=[q for q in W if not q.startswith(('bars=','n=','style='))]+['style=ladder2','rungs='+','.join('%.2f'%((x-a[ax])/(b[ax]-a[ax])*La) for x,_ in g),'rungs2='+','.join('%.2f'%((y-d_[ax])/(c_[ax]-d_[ax])*Lb) for _,y in g)]
    if w[0]=='AR':   # the point read is the middle of the SHAFT; the sign's own middle lies half a meter toward its branch
        import math; q=dict(x.split('=') for x in W if '=' in x); a=math.radians(float(q['dir'])); sg={'RT':-1,'LT':1}.get(q['kind'],0)*.5; P=[(P[0][0]-math.sin(a)*sg,P[0][1]+math.cos(a)*sg)]
    add('%s  %s'%(w[0],' '.join([f(p) for p in P]+W))+('   # '+note if note else ''))
for z,L in out.items(): open(PZ+'/%s.txt'%z,'w',newline='\n').write('# %s, read by LANES 12-28 off strips.py sheets. photo shift: applied\n'%z+'\n'.join(L)+'\n'); print(z,len(L),'items',len(trk[z]),'car lanes')
T=[l for l in open(PZ+'/tracks.txt').read().split('\n') if l and ZJ.get(l.split()[0],{'file':'?'})['file'] not in out]; open(PZ+'/tracks.txt','w',newline='\n').write('\n'.join(T+[l for z in trk for l in trk[z]])+'\n')
