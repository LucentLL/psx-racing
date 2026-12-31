# street.py : small helpers to move street lines in the city file and write it again (used by r9.py): read, node, line, lane record, write
import sys,struct; sys.path[:0]=['D:/Claude Code/wt/lanes1224/tools/city','D:/Claude Code/wt/lanes1224/tools/city/roadpaint']
import numpy as np,lanes_census as LC,plan_extend as PE; from ghash import ghash; from scipy.interpolate import CubicSpline
from scipy.ndimage import gaussian_filter1d as gf
def cum(Q):   # (12-31: the same numbers as np.r_ and np.c_, four times faster)
    Q=np.asarray(Q); d=Q[1:]-Q[:-1]; o=np.empty(len(Q)); o[0]=0; np.cumsum(np.hypot(d[:,0],d[:,1]),out=o[1:]); return o
def _at(Q,K,s): Q=np.asarray(Q); x=np.interp(s,K,Q[:,0]); o=np.empty((np.size(x),2)); o[:,0]=x; o[:,1]=np.interp(s,K,Q[:,1]); return o
def at(Q,s): return _at(Q,cum(Q),s)
def spl(Q,t0=None,t1=None,d=1.5):
    Q=np.asarray(Q,float); s=cum(Q); u=lambda t:np.array(t)/np.hypot(*t); g=CubicSpline(s,Q,bc_type=((1,u(t0)) if t0 is not None else (2,np.zeros(2)),(1,u(t1)) if t1 is not None else (2,np.zeros(2)))); return g(np.linspace(0,s[-1],int(s[-1]/d)+2))
def tan(Q,s): K=cum(Q); q=_at(Q,K,[min(s+.7,K[-1]),max(0,s-.7)]); d=q[0]-q[1]; return d/np.hypot(*d)
def near(Q,p): s=np.arange(0,cum(Q)[-1]+.05,.1); return float(s[np.hypot(*(at(Q,s)-p).T).argmin()])
def off(Q,p): s=near(Q,p); t=tan(Q,s); return float((np.array(p)-at(Q,[s])[0])@np.array([-t[1],t[0]]))
def turn(p,w=12): p=at(p,np.arange(0,cum(p)[-1]+.01,1.)); d=np.diff(p,axis=0); a=np.degrees(np.unwrap(np.arctan2(d[:,1],d[:,0]))); return max([abs(a[y]-a[x]) for x in range(len(a)) for y in range(x,min(len(a),x+w))] or [0])
class City:
    def __init__(c,f):
        b=open(f,'rb').read(); c.mg,c.ver,ns=struct.unpack_from('<Iii',b,0); c.T=[struct.unpack_from('<4sii',b,12+12*i) for i in range(ns)]; c.S={t:b[o:o+l] for t,o,l in c.T}; nd,c.E=LC.read_city(f)[:2]; c.N=[np.array(n[:2],float) for n in nd]; c.P=[np.array(e['pts'],float).reshape(-1,2) for e in c.E]; c.OLD=[p for p in c.P]; c.ab=[(e['a'],e['b']) for e in c.E]; c.mn=set(); c.mp=set()
    def node(c,n,p): c.N[n]=np.array(p,float); c.mn.add(n)
    def line(c,i,Q): Q=np.array(Q,float); Q[0]=c.N[c.ab[i][0]]; Q[-1]=c.N[c.ab[i][1]]; c.P[i]=Q; c.mp.add(i)
    def write(c,f):
        S=c.S; node=bytearray(S[b'NODE']); [struct.pack_into('<ff',node,4+9*n,*map(float,c.N[n])) for n in c.mn]; S[b'NODE']=bytes(node); ed=bytearray(S[b'EDGE']); [struct.pack_into('<H',ed,4+35*i+33,len(c.P[i])) for i in c.mp]; S[b'EDGE']=bytes(ed)
        S[b'PNTS']=struct.pack('<i',sum(map(len,c.P)))+b''.join(p.astype('<f4').tobytes() for p in c.P)
        def w():
            o=12+12*len(c.T); h=struct.pack('<Iii',c.mg,c.ver,len(c.T)); body=b''
            for t,_,_ in c.T: h+=struct.pack('<4sii',t,o+len(body),len(S[t])); body+=S[t]
            open(f,'wb').write(h+body)
        w(); E=LC.read_city(f)[1]; be=struct.unpack('<4I',S[b'BEND']); S[b'BEND']=struct.pack('<4I',be[0],ghash(E),be[2],ghash(E,25560)); w()
class Lanes:
    def __init__(l,f): b=open(f,'rb').read(); l.h=b[:12]; r,l.t=PE.lane_records(b); l.r=[bytes(x) for x in r]
    def hdr(l,i): r=l.r[i]; return 3+(5 if r[2]&8 else 0)+(2 if r[2]&32 else 0)
    def get(l,i,L):
        """[s,left,right,S] knots"""
        r=l.r[i]; p=l.hdr(i)
        if not r[2]&1: return np.array([[0,np.nan,np.nan,0],[L,np.nan,np.nan,0]])
        n,s0=struct.unpack_from('<Hf',r,p); a=np.frombuffer(r,'<i2',3*(n+2),p+6).reshape(-1,3).astype(float); a[a==-32768]=np.nan; ds=(L-2*s0)/(n-1) if n>1 else 0; return np.c_[np.r_[0,s0+ds*np.arange(n),L],a/100]
    def put(l,i,L,S=None,left=None,right=None,step=10.):
        """S, left, right: [[s,value]..] or None = 0 / unknown; the lane set stays"""
        r=l.r[i]; p=l.hdr(i); m=max(1,int(L//step)); s0=(L-(m-1)*step)/2; k=np.r_[0,s0+step*np.arange(m),L]
        def v(t,d): 
            if t is None: return np.full(len(k),d)
            t=np.array(t,float); y=np.interp(k,t[:,0],t[:,1]); y[(k<t[0,0]-step/2)|(k>t[-1,0]+step/2)]=d if d!=d else y[(k<t[0,0]-step/2)|(k>t[-1,0]+step/2)]; return y
        q=lambda x:-32768 if x!=x else int(round(100*x)); a=np.c_[v(left,np.nan),v(right,np.nan),v(S,0.)]
        l.r[i]=r[:2]+bytes([r[2]|1])+r[3:p]+struct.pack('<Hf',m,s0)+b''.join(struct.pack('<hhh',*map(q,x)) for x in a)
    def setn(l,i,to,n,frm=None): l.r[i]=struct.pack("<BBB",to if frm is None else frm,to if frm is not None and frm!=to else 255,8|16)+bytes([n,0,0,0,0])   # frm = the profile the map has, to = the one the photo asks for
    def write(l,f): open(f,'wb').write(l.h+b''.join(l.r)+l.t)
def rules(l):
    t=l.t; assert t[:4]==b'TRNS'; n,=struct.unpack_from('<i',t,4); return [struct.unpack_from('<iBBBff',t,8+15*i) for i in range(n)],t[8+15*n:]
def five(l,i):   # a record with 10 m stations (its first one stands 5 m or more from the end) to 5 m stations: the mark 16 makes the program read them so (MEDIANS 12-29: seven pieces were read at the wrong places)
    r=l.r[i]
    if not r or len(r)<9 or not r[2]&1: return False
    p=3+(5 if r[2]&8 else 0)+(2 if r[2]&32 else 0); m,s0=struct.unpack_from('<Hf',r,p)
    if s0<5: return False
    L=2*s0+10*(m-1); at=np.r_[0.,s0+10*np.arange(m),L]; V=np.array([struct.unpack_from('<hhh',r,p+6+6*k) for k in range(m+2)],float); n=max(1,int(L//5)); q=(L-(n-1)*5)/2; to=np.r_[0.,q+5*np.arange(n),L]; W=[]
    for c in range(3): ok=V[:,c]!=-32768; W.append(np.interp(to,at[ok],V[ok,c]).round() if ok.any() else np.full(len(to),-32768.))
    l.r[i]=r[:p]+struct.pack('<Hf',n,q)+b''.join(struct.pack('<hhh',*map(int,w)) for w in np.array(W).T); return True
def rule_add(l,ids):
    R,rest=rules(l); have={r[0] for r in R if r[3]==16}; new=[i for i in ids if i not in have]; [five(l,i) for i in new]; R+=[(i,0,0,16,0.,0.) for i in new]; l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; return new
