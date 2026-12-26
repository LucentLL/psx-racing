# BAKEDATA=folder of the bake's files, PAINT_ZONES=folder; add_street.py root_in root_out stubs.json [lines.json] : a street the photo shows and the map lacks, put BEHIND all others (numbers stay), and every plan file made for the longer list
# stubs.json: [{"frame":"SB","node":12882,"pts":[[u,v]..],"name_of":21029,"lanes":3,"set":[1,2,17,0,0],"sides":[[s,left,right]..]}]   ("to": number of the node where it ends, else it ends in a new node; one-way like the street "name_of")
import sys,struct,json,os,shutil; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import numpy as np, plan_extend as PE, lanes_census as LC, paintzones as Z
src,dst=A[0],A[1]; ST=json.load(open(A[2])); BD=os.environ.get('BAKEDATA','.')+'/'
R='Assets/PSXRacing/Resources/'; C='CityPlan/'
if os.path.abspath(src)!=os.path.abspath(dst): shutil.copytree(src,dst,dirs_exist_ok=True)
b=open(src+'/'+R+'charlotte_city.bytes','rb').read(); mg,ver,ns=struct.unpack_from('<Iii',b,0); T=[struct.unpack_from('<4sii',b,12+12*i) for i in range(ns)]; S={t:b[o:o+l] for t,o,l in T}
nn,=struct.unpack_from('<i',S[b'NODE'],0); ne,=struct.unpack_from('<i',S[b'EDGE'],0); npt,=struct.unpack_from('<i',S[b'PNTS'],0); nl,=struct.unpack_from('<i',S[b'LSET'],0); assert nl==ne
node,edge,pnts,lset=S[b'NODE'][4:],S[b'EDGE'][4:],S[b'PNTS'][4:],S[b'LSET'][4:]; recs=[]; n0,e0=nn,ne
for q in ST:
    O,d,n=Z.frame(q['frame']); P=[tuple(np.float32(O+d*u+n*v)) for u,v in q['pts']]; P[0]=struct.unpack_from('<ff',node,9*q['node'])
    a,bb,nm=struct.unpack_from('<iii',edge,35*q['name_of']); r=list(struct.unpack_from('<iiiBBBbfffBIH',edge,35*q['name_of']))
    to=q.get('to'); new=to is None
    if not new: P[-1]=struct.unpack_from('<ff',node,9*to)
    r[0],r[1],r[5],r[11],r[12]=q['node'],nn if new else to,q['lanes'],4200000100+ne-e0,len(P); edge+=struct.pack('<iiiBBBbfffBIH',*r)
    node+=struct.pack('<ffB',*map(float,P[-1]),4) if new else b''; pnts+=b''.join(struct.pack('<ff',*map(float,p)) for p in P); npt+=len(P)
    lset+=struct.pack('<BBBBHBB',q['set'][0],q['set'][1],q['set'][2]&15,0,0,1,0)
    L=sum(float(np.hypot(p[0]-w[0],p[1]-w[1])) for p,w in zip(P,P[1:])); prof=LC.index_for(r[3],False,bool(r[4]&2),q['lanes'],False)
    k=max(1,int(L//4)); s0=(L-(k-1)*4)/2 if k>1 else L/2; 
    at=[0.]+[(L-(max(1,int(L//10))-1)*10)/2+10*j for j in range(max(1,int(L//10)))]+[L]; Q=np.array(q['sides'],float); lr=[(np.interp(s,Q[:,0],Q[:,1]),np.interp(s,Q[:,0],Q[:,2])) for s in at]
    recs.append(struct.pack('<BBB',prof,255,1|8|16)+bytes(q['set'])+struct.pack('<Hf',len(at)-2,at[1])+b''.join(struct.pack('<hhh',round(x*100),round(y*100),0) for x,y in lr))
    print('street %d from node %d to %s node %d, %.1f m, profile %d, name %d, sides at'%(ne,q['node'],'new' if new else 'old',r[1],L,prof,nm),[round(s,1) for s in at]); nn+=new; ne+=1
# "lines": a street's points anew between its two ends (frame u,v), as many points as it had
import paintplan as pp
MV=json.load(open(A[3])) if len(A)>3 else {}
if MV:
    P0=0; at=[]
    for i in range(ne): k,=struct.unpack_from('<H',edge,35*i+33); at.append((P0,k)); P0+=k
    pnts=bytearray(pnts)
    for i,m in MV.items():
        i=int(i); o,k=at[i]; O,d,n=Z.frame(m['frame']); W0=np.array([struct.unpack_from('<ff',pnts,8*(o+j)) for j in range(k)]); X=pp.smooth(np.array([O+d*u+n*v for u,v in m['pts']]),.25,m.get('lam',2.))
        if m.get('from'):   # the old line goes on from this point of it
            f=int(np.argmin(np.hypot(*(W0-(O+d*m['pts'][-1][0]+n*m['pts'][-1][1])).T))); X=np.r_[X[:-1],W0[f+1:]] if f+1<k else X
        s=np.r_[0,np.cumsum(np.hypot(*np.diff(X,axis=0).T))]; q=np.linspace(0,s[-1],k); Y=np.c_[np.interp(q,s,X[:,0]),np.interp(q,s,X[:,1])]; Y[0]=W0[0]; Y[-1]=W0[-1]
        for j in range(k): struct.pack_into('<ff',pnts,8*(o+j),*map(float,Y[j]))
        L0=np.hypot(*np.diff(W0,axis=0).T).sum(); mv=max(min(np.hypot(*(y-w)) for w in W0) for y in Y); print('street %d: line anew, %.1f -> %.1f m, at most about %.1f m from the old one'%(i,L0,s[-1],mv))
    pnts=bytes(pnts)
S[b'NODE']=struct.pack('<i',nn)+node; S[b'EDGE']=struct.pack('<i',ne)+edge; S[b'PNTS']=struct.pack('<i',npt)+pnts; S[b'LSET']=struct.pack('<i',ne)+lset
def write():
    o=12+12*len(T); h=struct.pack('<Iii',mg,ver,len(T)); body=b''
    for t,_,_ in T: h+=struct.pack('<4sii',t,o+len(body),len(S[t])); body+=S[t]
    open(dst+'/'+R+'charlotte_city.bytes','wb').write(h+body)
write(); import ghash as H; E=LC.read_city(dst+'/'+R+'charlotte_city.bytes')[1]
be=struct.unpack('<4I',S[b'BEND']); S[b'BEND']=struct.pack('<4I',be[0],H.ghash(E),be[2],H.ghash(E,25560)); print('BEND',[hex(x) for x in be],'->',[hex(x) for x in struct.unpack('<4I',S[b'BEND'])]); write()
def old(f): 
    p=src+'/'+f; return open(p if os.path.exists(p) else BD+f,'rb').read()
def cnt(f,nodes):
    x=bytearray(old(f)); assert struct.unpack_from('<i',x,8)[0]==e0,f; struct.pack_into('<i',x,8,ne)
    if nodes: assert struct.unpack_from('<i',x,12)[0]==n0,f; struct.pack_into('<i',x,12,nn)
    open(dst+'/'+f,'wb').write(x)
for f in ('medianplan','mouths','crosswalks'): cnt(R+'charlotte_%s.bytes'%f,False)
cnt(R+'charlotte_patchnodes.bytes',True); cnt(C+'charlotte_patchplan.bytes',True); cnt(C+'charlotte_outlines.bytes',True); cnt(C+'charlotte_lotplan.bytes',False)
for f in ('laneplan','laneplan_read'):
    x=old(R+'charlotte_%s.bytes'%f); a,t=PE.lane_records(x); assert len(a)==e0; open(dst+'/'+R+'charlotte_%s.bytes'%f,'wb').write(struct.pack('<4sii',b'PLNP',3,ne)+b''.join(a+recs)+t)
x=old(R+'charlotte_walkplan.bytes'); a=PE.walk_records(x); w=b''.join(a); assert len(w)+12==len(x) and len(a)==e0; open(dst+'/'+R+'charlotte_walkplan.bytes','wb').write(struct.pack('<4sii',b'PWPL',1,ne)+w+(struct.pack('<Hf',1,5.)+bytes(6))*len(recs))
k=dst+'/'+R+'charlotte_keepground.bytes'; os.path.exists(k) and os.remove(k); print('files for %d streets, %d nodes; keepground has to be baked anew'%(ne,nn))
