# cwset.py CITY CROSSWALKS TRACEDIR OUT PLACE:NODE[,NODE].. : the arms' crosswalk records (curb ramps, walkers' signals, stop lines ask them) set to the traced crosswalks: d0 out from the node on the arm's own line,
# depth, k = meters out per meter to the right. An arm whose photo has none gets state 1.
import sys,os; CT,CW,D,OUT,*PL=sys.argv[1:]; os.environ['PAINT_ZONES']=D; sys.argv=['x']; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from street import *; import paintzones as Z,paintplan as pp
c=City(CT); b=open(CW,'rb').read(); ne,n=struct.unpack_from('<ii',b,8); R={}
for i in range(n): k,s,d0,dp,sl=struct.unpack_from('<iBhBb',b,16+9*i); R[k]=(s,d0,dp,sl)
for a in PL:
    nm,nd=a.split(':'); nd=list(map(int,nd.split(','))); C=[np.array(it['xy'],float)[:4] for it in pp.load('%s/%s.txt'%(D,nm)) if it['kind']=='CW']
    for i,e in enumerate(c.E):
        for end,v in ((0,e['a']),(1,e['b'])):
            if v not in nd or (e['b'] if end==0 else e['a']) in nd: continue
            Q=c.P[i] if end==0 else c.P[i][::-1]; s=cum(Q); hit=None
            for q in C:
                S=[(q[0],q[1]),(q[2],q[3])]; r=[]
                for g,h in S:
                    for k in range(len(Q)-1):
                        w=Q[k+1]-Q[k]; o=h-g; den=w[0]*o[1]-w[1]*o[0]
                        if abs(den)<1e-9: continue
                        z=g-Q[k]; t=(z[0]*o[1]-z[1]*o[0])/den; m=(z[0]*w[1]-z[1]*w[0])/den
                        if (0<=t<=1 or k==0 and t<0 and t*np.hypot(*w)>-4) and -.15<=m<=1.15:
                            u=w/np.hypot(*w); rt=np.array([u[1],-u[0]]); o=o if o@rt>0 else -o; r.append((s[k]+t*np.hypot(*w),(o@u)/(o@rt))); break
                if len(r)==2 and min(r)[0]<25: r.sort(); hit=(r[0][0],r[1][0]-r[0][0],np.mean([x[1] for x in r])) if hit is None or r[0][0]<hit[0] else hit
            k=i<<1|end; old=R.get(k); new=(2,int(round(hit[0]*100)),max(1,int(round(hit[1]*10))),int(np.clip(round(hit[2]*100),-60,60))) if hit else (1,0,30,0); R[k]=new
            print(nm,i,'end',end,'old',(old[0],old[1]/100,old[2]/10,old[3]/100) if old else None,'new',(new[0],new[1]/100,new[2]/10,new[3]/100))
open(OUT,'wb').write(b[:12]+struct.pack('<i',len(R))+b''.join(struct.pack('<iBhBb',k,*R[k]) for k in sorted(R)))
