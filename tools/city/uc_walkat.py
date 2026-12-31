# uc/walkat.py DATA TILES s0 s1 step [side S|N] : where the finished walk lies behind the curb against the walk plan's own row (survey), for every station; difference over 0.6 m or a missing walk = fault
import sys,os,struct; os.environ.setdefault('OWEND','4300'); A=sys.argv; sys.argv=['x',A[2],'uc/ow117/drives.json']; exec(open('uc/mouthgap.py').read().split("bad=0")[0]); import streetfile as F
D=A[1]; s0,s1,st=map(float,A[3:6]); sides=A[6] if len(A)>6 else 'SN'; k=F.Kit(D); b=open(D+'/Assets/PSXRacing/Resources/charlotte_walkstrip.bytes','rb').read(); _,ne=struct.unpack_from('<ii',b,4); p=12; E={}
for e in range(ne): n,=struct.unpack_from('<H',b,p); E[e]=(n,p); p+=6+4*n+1
import ow as _o; al=[e for e in range(len(k.E)) if str(k.names[k.E[e][2]]).startswith(_o.MAIN) and k.E[e][3]==_o.CLS]; SG=[]
for e in al:
    P=np.asarray(k.P[e],float); L=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]
    for i in range(len(P)-1): SG.append((e,P[i],P[i+1],L[i]))
SA=np.array([g[1] for g in SG]); SB=np.array([g[2] for g in SG]); lone=lambda e:bool(k.E[e][4]&2)
def plan(c,sd):   # c = curb point, sd = +1 north of the road
    ab=SB-SA; f=np.clip(((c-SA)*ab).sum(1)/np.maximum((ab**2).sum(1),1e-9),0,1); d=np.hypot(*(c-SA-ab*f[:,None]).T); i=int(np.argmin(d)); e,a,bb,l0=SG[i]; t=ab[i]/np.hypot(*ab[i]); s=l0+f[i]*np.hypot(*ab[i]); left=t[0]*(c-a)[1]-t[1]*(c-a)[0]>0; n,q=E[e]
    if n==0: return None
    s_=struct.unpack_from('<f',b,q+2)[0]; x=min(max((s-s_)/10,0),n-1); r=np.frombuffer(b[q+6:q+6+4*n],np.uint8).reshape(-1,4)*.1; j=int(round(x)); lo,hi=max(0,j-1),min(n-1,j+1); z=0 if left else 1; return e,[(r[m][z],r[m][2+z]) for m in(lo,j,hi)]
import olblock as _O, shapely; from shapely.geometry import Polygon; from shapely.ops import unary_union
UN=unary_union([Polygon(b['ring']).buffer(0) for b in _O.read(D+'/CityPlan/charlotte_outlines.bytes')[1]]).buffer(1.6,join_style=2).buffer(-1.9,join_style=2); shapely.prepare(UN)   # (12-31: the road's edge comes from the outlines; it was "more than 9 m from the middle", which only fits Albemarle: on Tryon's 30 ft one-way part it called 279 of 483 places wrong)
bad=[]; tot=0
for s in np.arange(s0,s1+.1,st):
    for sd,nm in((-1,'S'),(1,'N')):
        if nm not in sides: continue
        ys=np.arange(7,7+sd*40,sd*.2); K=[]; H=[]
        for y in ys: q=top(*ow.xy([(s,y)])[0]); K.append(q[1] if q else '.'); H.append(q[0] if q else 0)
        ks=''.join(K); i=0
        # last asphalt before the curb: the road's edge = first run of non asphalt that is not the median (past 7 m from the middle line of the zone)
        Q=ow.xy([(s,y) for y in ys]); hin=shapely.contains_xy(UN,Q[:,0],Q[:,1]); lo=next((m for m in range(len(ys)) if hin[m]),None); lo=next((m for m in range(lo,len(ys)) if not hin[m]),None) if lo is not None else None; j=next((m for m in range(lo,len(ks)) if ks[m]!='a'),None) if lo is not None else None
        if j is None: continue
        c=ow.xy([(s,ys[j])])[0]; pl=plan(c,sd)
        if pl is None: continue
        w=ks[j:j+45]; m0=len(w)-len(w.lstrip('c')); rest=w[m0:]
        if m0>=5 and m0*.2>1.2: got=(0.,m0*.2)
        else:
            g=len(rest)-len(rest.lstrip('g')); r2=rest[g:]; c2=len(r2)-len(r2.lstrip('c')); got=((m0+g)*.2,c2*.2) if g and c2>=4 else None
        want=[x for x in pl[1] if x[1]>=.8]; tot+=1
        if not want and got is None: continue
        if len(want)<3 and got is None: continue
        if got is None or want and (got[0]<min(x[0] for x in want)-.9 or got[0]>max(x[0] for x in want)+1.1): bad.append((nm,s,got,pl[1][1]))
o=[]
for nm in 'SN':
    B=[x for x in bad if x[0]==nm]; i=0
    while i<len(B):
        j=i
        while j+1<len(B) and B[j+1][1]-B[j][1]<=2.1*st: j+=1
        o.append((nm,B[i][1],B[j][1],B[(i+j)//2][2],B[(i+j)//2][3])); i=j+1
for x in sorted(o,key=lambda x:x[1]): print('%s %.0f..%.0f tile %s plan %s'%(x[0],x[1],x[2],x[3] and tuple(round(float(v),1) for v in x[3]),tuple(round(float(v),1) for v in x[4])))
print(tot,'places,',len(bad),'off')
