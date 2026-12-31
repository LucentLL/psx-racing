# streetfile.py : street file and every plan that goes with it: split a piece of street, put streets behind all others. Used by a change script (uc/set6.py).
#   K=Kit(folder with Assets/PSXRacing/Resources and CityPlan); K.split(edge,s) -> (node, new edge); K.node(p); K.street(a,pts,b or None,...) ; K.save(out)
# The first part of a split piece keeps its number and its start; what lies behind the cut goes over to the new piece (number behind all others), with its distances counted from the cut.
import sys,struct,os,shutil,numpy as np
sys.path[:0]=[r'D:\Claude Code\wt\ground\tools\city',r'D:\Claude Code\wt\ground\tools\city\roadpaint']
import lanes_census as LC,plan_extend as PE,ghash as H
R='Assets/PSXRacing/Resources/'; C='CityPlan/'
cum=lambda Q:np.r_[0,np.cumsum(np.hypot(*np.diff(np.asarray(Q,float),axis=0).T))]
at=lambda Q,s:np.array([np.interp(s,cum(Q),np.asarray(Q)[:,0]),np.interp(s,cum(Q),np.asarray(Q)[:,1])])
def grid(L,step=10.): n=max(1,int(L//step)); return n,(L-(n-1)*step)/2 if n>1 else L/2
class Kit:
    def __init__(k,d):
        k.d=d; k.rd=lambda f:open(d+'/'+f,'rb').read(); b=k.rd(R+'charlotte_city.bytes'); k.mg,k.ver,ns=struct.unpack_from('<Iii',b,0); k.T=[struct.unpack_from('<4sii',b,12+12*i)[0] for i in range(ns)]; k.S={}
        for i in range(ns): t,o,l=struct.unpack_from('<4sii',b,12+12*i); k.S[t]=b[o:o+l]
        S=k.S; nn,=struct.unpack_from('<i',S[b'NODE'],0); ne,=struct.unpack_from('<i',S[b'EDGE'],0); k.n0,k.e0=nn,ne; k.N=[list(struct.unpack_from('<ffB',S[b'NODE'],4+9*i)) for i in range(nn)]; k.E=[list(struct.unpack_from('<iiiBBBbfffBIH',S[b'EDGE'],4+35*i)) for i in range(ne)]
        k.P=[]; p=4
        for e in k.E: k.P.append(np.frombuffer(S[b'PNTS'],'<f4',2*e[12],p).reshape(-1,2).astype(float)); p+=8*e[12]
        k.LS=[S[b'LSET'][4+8*i:12+8*i] for i in range(ne)]; k.read_names(); k.read_h(); k.cuts=[]
        k.lane={f:PE.lane_records(k.rd(R+'charlotte_%s.bytes'%f)) for f in('laneplan','laneplan_read')}; k.lane={f:([bytes(x) for x in a],bytearray(t)) for f,(a,t) in k.lane.items()}
        k.walk=[bytes(x) for x in PE.walk_records(k.rd(R+'charlotte_walkplan.bytes'))]; k.strip=k.read_strip(k.rd(R+'charlotte_walkstrip.bytes')); k.log=[]
    # ---- names, heights, planting strips
    def read_names(k):
        b=k.S[b'NAME']; n,=struct.unpack_from('<i',b,0); p=4; k.names=[]
        for _ in range(n):
            l=sh=0
            while 1:
                c=b[p]; p+=1; l|=(c&127)<<sh; sh+=7
                if c<128: break
            k.names.append(b[p:p+l].decode('utf-8')); p+=l
        assert p==len(b),(p,len(b))
    def put_names(k):
        o=struct.pack('<i',len(k.names))
        for x in k.names:
            x=x.encode('utf-8'); l=len(x)
            while l>127: o+=bytes([l&127|128]); l>>=7
            o+=bytes([l])+x
        return o
    def name(k,s):
        if s not in k.names: k.names.append(s)
        return k.names.index(s)
    def read_h(k):
        r=k.S[b'RPRF']; p=4; k.H={}
        for _ in range(struct.unpack_from('<i',r,0)[0]):
            e,n,q=struct.unpack_from('<iHh',r,p); p+=8; y=[q]
            for _ in range(1,n):
                d,=struct.unpack_from('<b',r,p); p+=1
                if d==-128: d,=struct.unpack_from('<h',r,p); p+=2
                q+=d; y.append(q)
            m=r[p]; p+=1; k.H[e]=(np.array(y),[struct.unpack_from('<HH',r,p+4*j) for j in range(m)]); p+=4*m
    def put_h(k):
        o=struct.pack('<i',len(k.H))
        for e in sorted(k.H):
            y,m=k.H[e]; y=[int(v) for v in y]; o+=struct.pack('<iHh',e,len(y),y[0])
            for a,b in zip(y,y[1:]): d=b-a; o+=struct.pack('<b',d) if -128<d<128 else struct.pack('<bh',-128,d)
            o+=bytes([len(m)])+b''.join(struct.pack('<HH',*x) for x in m)
        return o
    def read_strip(k,b):
        p=12; o=[]
        for e in range(struct.unpack_from('<4sii',b,0)[2]): n,s0=struct.unpack_from('<Hf',b,p); o.append((n,s0,b[p+6:p+6+4*n],b[p+6+4*n])); p+=7+4*n
        k.stail=b[p:]; return o
    # ---- a piece's lane record: header, knots [s,left,right,shift] in cm
    @staticmethod
    def lrec(r,L):
        p=3+(5 if r[2]&8 else 0)+(2 if r[2]&32 else 0)
        if not r[2]&1: return r[:p],None
        n,s0=struct.unpack_from('<Hf',r,p); a=np.frombuffer(r,'<i2',3*(n+2),p+6).reshape(-1,3); ds=(L-2*s0)/(n-1) if n>1 else 0.; return r[:p],(np.r_[0,s0+ds*np.arange(n),L],a)   # 10 m stations or 5 m (mark 16): the spacing follows from the length (12-30: 5 m records were read at the wrong places)
    @staticmethod
    def lput(h,kn,L,f):
        if kn is None: return h
        n,s0=grid(L); s=np.r_[0,s0+10.*np.arange(n),L]; S,a=kn; o=h+struct.pack('<Hf',n,s0)
        for x in s:
            x=f(x); j=int(np.clip(np.searchsorted(S,x,'right')-1,0,len(S)-2)); t=np.clip((x-S[j])/max(1e-6,S[j+1]-S[j]),0,1); u,v=a[j].astype(int),a[j+1].astype(int)
            o+=struct.pack('<hhh',*[int(round(p+(q-p)*t)) if p!=-32768 and q!=-32768 else (p if t<.5 else q) for p,q in zip(u,v)])
        return o
    def L(k,e): return cum(k.P[e])[-1]
    def node(k,p,ctl=0): k.N.append([float(np.float32(p[0])),float(np.float32(p[1])),ctl]); return len(k.N)-1
    # ---- split
    def split(k,e,s,ctl=0):
        Q=k.P[e]; c=cum(Q); L=c[-1]; assert 1<s<L-1; p=at(Q,s); n=k.node(p,ctl); p=np.array(k.N[n][:2]); i=int(np.searchsorted(c,s)); A=np.vstack([Q[:i][c[:i]<s-.3],p]); B=np.vstack([p,Q[i:][c[i:]>s+.3]]); f=len(k.E); b=k.E[e][1]
        r=list(k.E[e]); r[0],r[12]=n,len(B); k.E.append(r); k.P.append(B); k.LS.append(k.LS[e]); k.E[e][1]=n; k.E[e][12]=len(A); k.P[e]=A; LA,LB=k.L(e),k.L(f)
        for q in k.lane:
            a,_=k.lane[q]; h,kn=k.lrec(a[e],L); a.append(k.lput(h,kn,LB,lambda x:s+x*(L-s)/LB)); a[e]=k.lput(h,kn,LA,lambda x:x*s/LA)
        w=k.walk[e]; n0,s0=struct.unpack_from('<Hf',w,0)
        def part(Lp,f_):
            m,z=grid(Lp); j=[int(np.clip(round((f_(z+10*q)-s0)/10),0,n0-1)) for q in range(m)] if n0 else []
            return (struct.pack('<Hf',len(j),z)+w[6:10]+b''.join(w[10+2*x:12+2*x] for x in j)),j,z
        wa,ja,za=part(LA,lambda x:x); wb,jb,zb=part(LB,lambda x:s+x); k.walk[e]=wa; k.walk.append(wb)
        n1,_,d,pv=k.strip[e]; assert n1==n0; k.strip[e]=(len(ja),za,b''.join(d[4*x:4*x+4] for x in ja),pv&3); k.strip.append((len(jb),zb,b''.join(d[4*x:4*x+4] for x in jb),pv&12))
        if e in k.H:
            y,m=k.H[e]; S=np.linspace(0,L,len(y)); mk=np.zeros(len(y),bool)
            for a_,b_ in m: mk[a_:b_+1]=True
            for q,Lp,o in((e,LA,0.),(f,LB,s)):
                nq=max(2,int(round(Lp/10))+1); t=o+np.linspace(0,Lp,nq); u=np.interp(t,S,mk.astype(float))>.5; ru=[]; j=0
                while j<nq:
                    if u[j]: j0=j; 
                    while j<nq and u[j]: j+=1
                    if j and u[j-1]: ru.append((j0,j-1))
                    j+=1
                k.H[q]=(np.round(np.interp(t,S,y)).astype(int),ru)
        k.cuts.append((e,s,f,L)); k.log.append('piece %d cut at %.1f of %.1f m: node %d, behind it piece %d'%(e,s,L,n,f)); return n,f
    # ---- a new street
    def street(k,a,pts,b,name,cls,nset,sides,oneway=False,speed=0,way=0,lanes=None,ctl=4,walk=(0,0)):
        """nset: lanes (forward, back, middle kind, forward turn only, back turn only); sides: [[s,left,right]..] in m from the line. The record holds BOTH as positive numbers (12-30: written with a minus the game drew the right half 2.5 m wide)"""
        P=np.array(pts,float); P[0]=k.N[a][:2]
        if b is None: b=k.node(P[-1],ctl)
        P[-1]=k.N[b][:2]; P=P.astype('<f4').astype(float); f=len(k.E); nl=lanes or nset[0]+nset[1]+(1 if nset[2]==2 else 0); k.E.append([a,b,k.name(name),cls,2 if oneway else 0,nl,0,0.,0.,0.,speed,way,len(P)]); k.P.append(P)
        k.LS.append(struct.pack('<BBBBHBB',nset[0],nset[1],nset[2],1,nset[3],nset[4],0) if 0 else struct.pack('<BBBBHBB',nset[0],nset[1],nset[2],0 if oneway else 1,0,0,0)); L=k.L(f); prof=LC.index_for(cls,False,oneway,nl,False); n,s0=grid(L); s=np.r_[0,s0+10.*np.arange(n),L]; W=np.array(sides,float)
        r=struct.pack('<BBB',prof,255,1|8|16)+bytes(nset)+struct.pack('<Hf',n,s0)+b''.join(struct.pack('<hhh',round(100*np.interp(x,W[:,0],W[:,1])),round(100*np.interp(x,W[:,0],np.abs(W[:,2]))),0) for x in s)
        for q in k.lane: k.lane[q][0].append(r)
        k.walk.append(struct.pack('<HfbbBB',n,s0,int(walk[0]>0),int(walk[1]>0),int(10*walk[0]),int(10*walk[1]))+bytes((int(10*walk[0]),int(10*walk[1])))*n); k.strip.append((n,s0,bytes(4*n),0)); k.log.append('street %d %s: node %d to %d, %.1f m, %d lanes'%(f,name,a,b,L,nl)); return f
    # ---- what stands at a distance along a cut piece
    def where(k,e,s,end=None):
        """a place (piece, distance) of the old file -> of the new one"""
        for a,c,f,L in k.cuts:
            if e==a and (s>c if end is None else end): e,s=f,s-c
        return e,s
    def behind(k,e):
        """the piece that now ends where piece e ended"""
        for a,c,f,L in k.cuts:
            if e==a: e=f
        return e
    def table(k,t,off,fmt,edge,at_=None,end=None):
        """rewrite n records of one section: edge = index of the piece in the record, at_ = indices of distances along it, end = function(record) -> stands at the end b"""
        b=bytearray(k.S[t]); n,=struct.unpack_from('<i',b,off); z=struct.calcsize(fmt); m=0
        for i in range(n):
            o=off+4+z*i; r=list(struct.unpack_from(fmt,b,o)); e=r[edge]
            if e not in k.cutset: continue
            if at_: g,x=k.where(e,r[at_[0]]); d=x-r[at_[0]]; r[edge]=g; r[at_[0]]=x; [r.__setitem__(q,r[q]+d) for q in at_[1:]]
            elif end(r): r[edge]=k.behind(e)
            if r!=list(struct.unpack_from(fmt,b,o)): struct.pack_into(fmt,b,o,*r); m+=1
        k.S[t]=bytes(b); k.log.append('  %s: %d records of cut pieces, %d moved over'%(t.decode(),n,m) if m else '  %s: nothing to move'%t.decode()); return off+4+z*n
    def trns(k,t):
        """the lists behind the lane plan: records of a cut piece"""
        if t[:4]!=b'TRNS': return t
        n,=struct.unpack_from('<i',t,4); o=b''; m=n; tail=bytes(t[8+15*n:]); out=[]
        for i in range(n):
            e,tr,sd,kd,a,b=struct.unpack_from('<iBBBff',t,8+15*i)
            if e not in k.cutset: out.append(bytes(t[8+15*i:23+15*i])); continue
            c=next(x for x in k.cuts if x[0]==e); s,f,L=c[1],c[2],c[3]; put=lambda e_,a_,b_:out.append(struct.pack('<iBBBff',e_,tr,sd,kd,a_,b_))
            if kd in(5,16,8,7,37): put(e,a,b); put(f,a,b)                       # the whole piece
            elif kd in(30,31,32,34,36): put(*((e,a,b) if a<=s else (f,a-s,b)))   # a place and a value
            elif kd in(0,2,4,9,10,11,12,13,14,15,6): put(f if tr==0 else e,a,b)  # the end the traffic runs to
            else:                                                                # from .. to
                if a<s: put(e,a,min(b,s))
                if b>s: put(f,max(0.,a-s),b-s)
        return b'TRNS'+struct.pack('<i',len(out))+b''.join(out)+tail
    def save(k,dst,src_more=()):
        S=k.S; ne,nn=len(k.E),len(k.N); k.cutset={c[0] for c in k.cuts}; f4=struct.pack
        S[b'NODE']=f4('<i',nn)+b''.join(f4('<ffB',*x) for x in k.N); S[b'NAME']=k.put_names(); S[b'EDGE']=f4('<i',ne)+b''.join(f4('<iiiBBBbfffBIH',*x) for x in k.E); S[b'PNTS']=f4('<i',sum(map(len,k.P)))+b''.join(p.astype('<f4').tobytes() for p in k.P); S[b'LSET']=f4('<i',ne)+b''.join(k.LS); S[b'RPRF']=k.put_h()
        k.table(b'SPAN',0,'<iff',0,(1,2)); k.table(b'TAGN',0,'<IIIBfif',5,(6,)); k.table(b'CULV',0,'<Iififff',3,(4,)); k.table(b'LENT',0,'<ifbf',0,(1,))
        o=k.table(b'TAPR',0,'<iBBBBffff',0,None,lambda r:r[1]==1)
        # every piece's own offset (TAPR, second list), bridge numbers, advisory speeds: the new piece has the old one's
        b=S[b'TAPR']; n,=struct.unpack_from('<i',b,o); rows=[struct.unpack_from('<iffff',b,o+4+20*i) for i in range(n)]; add=[(f,)+r[1:] for r in rows for a,c,f,L in k.cuts if r[0]==a]; S[b'TAPR']=b[:o]+f4('<i',n+len(add))+b''.join(f4('<iffff',*r) for r in rows+add)
        b=S[b'BRST']; n,=struct.unpack_from('<i',b,0); rows=[struct.unpack_from('<iI',b,4+8*i) for i in range(n)]; add=[(f,r[1]) for r in rows for a,c,f,L in k.cuts if r[0]==a]; S[b'BRST']=f4('<i',n+len(add))+b''.join(f4('<iI',*r) for r in rows+add)+b[4+8*n:]
        b=S[b'ADVS']; n,=struct.unpack_from('<i',b,0); rows=[struct.unpack_from('<iB',b,4+5*i) for i in range(n)]; add=[(f,r[1]) for r in rows for a,c,f,L in k.cuts if r[0]==a]; S[b'ADVS']=f4('<i',n+len(add))+b''.join(f4('<iB',*r) for r in rows+add)+b[4+5*n:]
        # SPLT: at a node, pieces u, a, b
        b=bytearray(S[b'SPLT']); n,=struct.unpack_from('<i',b,0)
        for i in range(n):
            r=list(struct.unpack_from('<iiiifff',b,4+28*i))
            for q in(1,2,3):
                if r[q] in k.cutset and k.E[r[q]][0]!=r[0]: r[q]=k.behind(r[q])
            struct.pack_into('<iiiifff',b,4+28*i,*r)
        S[b'SPLT']=bytes(b)
        b=bytearray(S[b'XING']); n,=struct.unpack_from('<i',b,0)
        for i in range(n):
            r=list(struct.unpack_from('<iiffB',b,4+17*i))
            for q in(0,1):
                if r[q] in k.cutset:
                    z=np.array(r[2:4]); g=lambda e:np.min(np.hypot(*(k.P[e]-z).T)); f=k.behind(r[q]); r[q]=f if g(f)<g(r[q]) else r[q]
            struct.pack_into('<iiffB',b,4+17*i,*r)
        S[b'XING']=bytes(b); k.rout()
        os.makedirs(dst+'/'+R,exist_ok=True); os.makedirs(dst+'/'+C,exist_ok=True); k.write(dst); E=LC.read_city(dst+'/'+R+'charlotte_city.bytes')[1]; be=struct.unpack('<4I',S[b'BEND']); S[b'BEND']=f4('<4I',be[0],H.ghash(E),be[2],H.ghash(E,25560)); k.write(dst)
        k.plans(dst); print(*k.log,sep='\n')
    def rout(k):
        b=k.S[b'ROUT']
        for c in k.cuts:
            if struct.pack('<i',c[0]) in b: print('LOOK: the race list in the street file may name piece',c[0])
    def write(k,dst):
        o=12+12*len(k.T); h=struct.pack('<Iii',k.mg,k.ver,len(k.T)); body=b''
        for t in k.T: h+=struct.pack('<4sii',t,o+len(body),len(k.S[t])); body+=k.S[t]
        open(dst+'/'+R+'charlotte_city.bytes','wb').write(h+body)
    def plans(k,dst):
        ne,nn=len(k.E),len(k.N); W=lambda f,x:open(dst+'/'+f,'wb').write(x)
        def cnt(f,nodes):
            x=bytearray(k.rd(f)); assert struct.unpack_from('<i',x,8)[0]==k.e0,f; struct.pack_into('<i',x,8,ne)
            if nodes: assert struct.unpack_from('<i',x,12)[0]==k.n0,f; struct.pack_into('<i',x,12,nn)
            return x
        # arms by (piece*2 + end b)
        for f,z in(('mouths',9),('crosswalks',9)):
            x=cnt(R+'charlotte_%s.bytes'%f,False); n,=struct.unpack_from('<i',x,12); m=0; assert len(x)==16+z*n,(f,len(x),n,z)
            for i in range(n):
                q,=struct.unpack_from('<i',x,16+z*i)
                if q&1 and q>>1 in k.cutset: struct.pack_into('<i',x,16+z*i,2*k.behind(q>>1)+1); m+=1
            W(R+'charlotte_%s.bytes'%f,x); k.log.append('  %s: %d arms moved over'%(f,m))
        # medians: knots by distance (0.1 m), pieces in order of their numbers
        x=cnt(R+'charlotte_medianplan.bytes',False); n,=struct.unpack_from('<i',x,12); p=16; B={}
        for _ in range(n): e,m=struct.unpack_from('<iH',x,p); p+=6; B[e]=[struct.unpack_from('<HBhh',x,p+7*i) for i in range(m)]; p+=7*m
        assert p==len(x)
        for a,s,f,L in k.cuts:
            K=B.get(a)
            if K: c=int(round(10*s)); B[a]=[r for r in K if r[0]<=c]; B[f]=[(r[0]-c,)+r[1:] for r in K if r[0]>c]; [B.pop(q) for q in(a,f) if not B[q]]
        W(R+'charlotte_medianplan.bytes',bytes(x[:12])+struct.pack('<i',len(B))+b''.join(struct.pack('<iH',e,len(B[e]))+b''.join(struct.pack('<HBhh',*r) for r in B[e]) for e in sorted(B)))
        W(R+'charlotte_patchnodes.bytes',cnt(R+'charlotte_patchnodes.bytes',True)); W(C+'charlotte_patchplan.bytes',cnt(C+'charlotte_patchplan.bytes',True)); W(C+'charlotte_outlines.bytes',cnt(C+'charlotte_outlines.bytes',True)); W(C+'charlotte_lotplan.bytes',k.lots(cnt(C+'charlotte_lotplan.bytes',False)))
        for f,(a,t) in k.lane.items(): W(R+'charlotte_%s.bytes'%f,struct.pack('<4sii',b'PLNP',3,ne)+b''.join(a)+k.trns(bytes(t)))
        W(R+'charlotte_walkplan.bytes',struct.pack('<4sii',b'PWPL',1,ne)+b''.join(k.walk)); W(R+'charlotte_walkstrip.bytes',struct.pack('<4sii',b'PWST',3,ne)+b''.join(struct.pack('<Hf',n,s0)+d+bytes([v]) for n,s0,d,v in k.strip)+k.stail)
        assert len(k.walk)==len(k.strip)==ne
    def lots(k,x):
        """the lots' mouths: polygon, piece, distance, side, half width, reach, from, to, flags"""
        gw,gh=struct.unpack_from('<ii',x,24); p=32+(gw*gh+7)//8; n,=struct.unpack_from('<i',x,p); p+=4
        for _ in range(n):
            nr,=struct.unpack_from('<H',x,p+1); p+=3
            for _ in range(nr): m,=struct.unpack_from('<H',x,p); p+=2+8*m
            p+=1+17*x[p]
        n,=struct.unpack_from('<i',x,p); p+=4; m=0
        for i in range(n):
            r=list(struct.unpack_from('<iifbffffB',x,p+30*i))
            if r[1] in k.cutset: g,s=k.where(r[1],r[2]); d=s-r[2]; m+=g!=r[1]; r[1]=g; r[2]=s; r[6]+=d; r[7]+=d; struct.pack_into('<iifbffffB',x,p+30*i,*r)
        k.log.append('  lots: %d mouths, %d moved over'%(n,m)); return x
