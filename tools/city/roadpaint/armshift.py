import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# armshift.py WAYS_WITHOUT_PLAN CITY PLAN TRACEDIR OUT PIECE.. : the whole cross section of a piece moved sideways (lane plan S, knots every 5 m, rule 16) until the game's lanes stand on the lanes read off the photo; side streets: the last
# traced direction carried straight on to the end of the piece. Lanes are matched from the middle of the street outward.
import sys,os; WY,CT,PL,D,OUT,*IDS=sys.argv[1:]; IDS=list(map(int,IDS)); os.environ['PAINT_ZONES']=D; sys.argv=['x']; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from street import *; import isl,paintzones as Z
l=Lanes(PL); c=City(CT); TR=[]; EQ=os.environ.get('EQ')=='1'; ANY=set(map(int,os.environ.get('ANY','').split(',')))if os.environ.get('ANY') else set()   # EQ=1: only where photo and game have the same number of lanes on a side (not for the pieces in ANY)
LIM={int(q.split(':')[0]):tuple(map(float,q.split(':')[1:])) for q in os.environ.get('LIM','').split()}   # LIM='piece:from:to ..': stations that count, the rest holds the end value
for q in open(D+'/tracks.txt'):
    if q[0]=='#' or ':' not in q: continue
    if q.split(":")[0].strip() in os.environ.get("SKIP","").split(";"): continue
    h,w=q.split(':',1); O,d,nn=Z.frame(h.split()[0]); w=np.array([list(map(float,x.split(','))) for x in w.split('#')[0].split()]); X=O+w[:,:1]*d+w[:,1:]*nn; n=h.split()[0]
    def on(a,b): t=(a-b)/np.hypot(*(a-b)); return a+t*75
    if n[-1] in 'we' and len(n)==3 and np.hypot(*(X[-1]-X[0]))>30:   # an arm that ends at the zone's rim: carried on, away from the crossing
        if abs(w[0,0])>abs(w[-1,0]): X=np.r_[[on(X[0],X[1])],X]
        else: X=np.r_[X,[on(X[-1],X[-2])]]
    TR.append((h.strip(),X))
COSM=float(os.environ.get('COSM','.5')); FAR=float(os.environ.get('FAR','99')); FEW=int(os.environ.get('FEW','4'))   # COSM: how parallel a traced lane must run; FAR: a station whose lanes stand farther off than this has caught another street's lane; FEW: stations needed
LN={}; RL=rules(l)[0]
for t,k,_,P in isl.ways(WY):
    if t=='L': LN[k]=P
def lat(P,p,t,sg,lim=16.):   # sideways place of a line at the station p with direction t; it must run the same way
    a=(P-p)@t; o=[]
    for k in np.flatnonzero((a[:-1]<=0)!=(a[1:]<=0)):
        v=P[k+1]-P[k]
        if (v@t)*sg<COSM*np.hypot(*v): continue
        x=P[k]+v*(a[k]/(a[k]-a[k+1])); y=(x-p)@np.array([-t[1],t[0]]); 
        if abs(y)<lim: o.append(float(y))
    return min(o,key=abs) if o else None
print('rule 16 added',rule_add(l,IDS))
for i in IDS:
    Q=c.P[i]; L=cum(Q)[-1]; s=np.arange(2.5,L-1,5.); p=at(Q,s); p2=at(Q,np.minimum(s+2,L)); p1=at(Q,np.maximum(s-2,0)); t=(p2-p1)/np.hypot(*(p2-p1).T)[:,None]; d=[]; far=0
    for x,a,b in zip(s,p,t):
        if i in LIM and not LIM[i][0]<=x<=LIM[i][1]: continue
        e=[]
        for sg in (1,-1):
            g=[lat(P,a,b,1) for k,P in sorted(LN.items()) if k[0]==i and k[1]==sg]; g=[v for v in g if v is not None]   # the file has every lane in the piece's own direction
            g.sort()
            if len(g)>1 and min(np.diff(g))<2.3:      # a lane that has not opened yet (no width) is not a lane here: the left one or the right one, as the plan's opening rule says
                if any(q[0]==i and q[2]==0 and q[3]==11 for q in RL): g.pop()
                elif any(q[0]==i and q[2]==1 and q[3]==11 for q in RL): g.pop(0)
            m=[]
            for h,P in TR:
                v=lat(P,a,b,sg)
                if v is not None and all(abs(v-w)>1.5 for w in m): m.append(v)
            if not g or not m: continue
            inner=max if sg>0 else min; g.sort(reverse=sg>0); m.sort(reverse=sg>0)    # a-b: the lane nearest to the middle lies farthest left
            if (c.E[i]['oneway'] or EQ and i not in ANY) and len(g)!=len(m): far+=1; continue
            e+=[(v-u) for u,v in zip(g,m)]
        if e and abs(np.median(e))<FAR: d.append((x,float(np.median(e)),float(np.ptp(e))))
    if len(d)<(FEW if L<60 else max(FEW,3)): print(i,'too few stations with traced lanes',len(d)); continue
    d=np.array(d); k=l.get(i,L); K=k[~np.isnan(k[:,3])]; w=np.convolve(np.r_[d[0,1],d[0,1],d[:,1],d[-1,1],d[-1,1]],[.1,.2,.4,.2,.1],'valid'); S=np.c_[s,np.interp(s,K[:,0],K[:,3])+np.interp(s,d[:,0],w)]; S=np.r_[[[0,S[0,1]]],S,[[L,S[-1,1]]]]
    side=lambda j:[(q[0],q[j]) for q in k if q[j]==q[j]] or None
    l.put(i,L,S,side(1),side(2),step=5.); print(i,'moved %.2f .. %.2f, now %.2f .. %.2f, lanes left %.2f beside the photo (spacing)%s'%(d[:,1].min(),d[:,1].max(),S[:,1].min(),S[:,1].max(),np.percentile(d[:,2],90)/2,' | %d stations with another number of lanes'%far if far else ''))
l.write(OUT)
