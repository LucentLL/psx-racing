# set9s.py DATA_IN DATA_OUT : the side streets the photo shows on the University City lap and our map had not (uc/st9.py). Three passes, because one pass may cut a piece only once.
# First part of a cut piece keeps its number; second parts and new streets stand behind all others. The way numbers go on from 4200000313.
import sys,json,os,shutil; sys.path.insert(0,'uc'); import streetfile as F,numpy as np
exec(open('uc/st6a.py').read().split("if __name__")[0].replace('print(','(lambda *a:None)(')); exec(open('uc/smooth6.py').read()); from st9b import S9
src,dst=sys.argv[1:3]; TMP='D:/Claude Code/scratch_1224/ground/t145/set9etmp'; way=[4200000313]; OUT={}; CUTS=[]
# name, class, stop bar, walk (left, right going out), widths: None = surveyed from .. to, else (left, right) by hand from the photo
T={'CLARK':('Clark Boulevard',1,1,(0,1.8),(18,150)),'EXEC':('University Executive Park Drive',1,1,(0,0),(14,92)),'HAMP':('Hampton Church Road',1,1,(0,0),(22,170)),'WEST':('',1,1,(1.8,1.8),(18,170)),
 'LEG':('',0,1,(0,0),(6.2,-6.2)),'NE':('',0,0,(0,0),(4.9,-4.9)),'NST':('',0,0,(0,0),(4.3,-4.3)),'DEP':('',1,1,(1.8,0),(4.9,-4.9)),'SOU':('',1,1,(1.8,1.8),(22,150)),'ISL':('',1,0,(1.8,0),(22,120)),'OLD':('',0,0,(0,0),(3.8,-3.8)),
 'DRV':('',0,1,(1.8,0),(5.,-5.)),'EX2':('',0,1,(0,0),(4.3,-4.3)),'EX3':('',0,1,(1.8,1.8),(4.,-4.)),
 'UPS':('University Professional Drive',1,1,(0,0),(5.2,-5.2)),'JWN':('',1,1,(0,0),(8.3,-9.4)),'JWS':('',1,1,(0,0),(9.6,-6.0)),'JWX':('',1,0,(0,0),(8.,-8.)),
 'A':('',0,0,(0,0),(5.2,-5.2)),'B':('',0,1,(0,0),(5.1,-5.1)),'C':('',0,1,(0,0),(4.5,-4.5))}
AT={'LEG':(0,),'WEST':(4044,4046),'NE':(13941,3167),'NST':(9716,9717),'DEP':(4032,4019),'SOU':(4015,4034),'ISL':(11621,),'OLD':(4055,4056)}   # joins at a node that is there
PASS=[[('CLARK',2272),('HAMP',2269),('C',13222),('LEG',0),('WEST',0),('NE',0),('NST',0),('DEP',0),('SOU',0),('ISL',0),('OLD',0)],[('EXEC',2272),('B',13222),('DRV',25596),('EX3',4046)],[('A',13222),('EX2',2272)],[('JWN',0),('JWS',0),('JWX',0),('UPS',0)]]
def near(k,e,p):
    Q=k.P[e]; c=cum(Q); s=np.arange(0,c[-1],.05); X=at(Q,s); j=int(np.argmin(np.hypot(*(X-p).T))); return s[j],X[j],float(np.hypot(*(X[j]-p)))
def one(k,n,e):
    p=np.array(S9[n],float); nm,cls,stop,walk,w=T[n]; hand=n in('LEG','NE','NST','DEP','OLD','A','B','C','DRV','EX2','EX3','JWN','JWS','JWX','UPS')
    if e:
        s,x,d=near(k,e,p[0]); L=k.L(e); assert d<4,(n,d); nd,f=k.split(e,float(s)); CUTS.append((e,float(s),f,L)); print(n,'cut %d at %.1f of %.1f'%(e,s,L),'%.1f m off'%d)
    else:
        c=[(float(np.hypot(*(np.array(q[:2])-p[0]))),i) for i,q in enumerate(k.N)]; c=sorted(c)[:3]; nd=c[0][1]; use=[i for i,r in enumerate(k.E) if nd in r[:2]]; print(n,'node %d'%nd,'%.1f m off'%c[0][0],'pieces',use,'next',c[1]); assert c[0][0]<2.5,(n,c)
    p[0]=k.N[nd][:2]; Q=smooth(p,4.) if n!='LEG' else smooth(p,3.); Q[0]=p[0]
    if n=='LEG': W=[[0,6.2,-7.6],[15,6.2,-7.8],[24,4.8,-7.8],[33,4.6,-7.2],[99,4.6,-7.]]
    elif n=='NE': W=[[0,8.,-4.],[18,8.2,-3.8],[30,7.,-3.4],[45,5.4,-3.9],[70,4.9,-4.9],[199,4.9,-4.9]]
    elif n=='OLD': W=[[0,5.,-5.],[12,4.8,-4.4],[24,4.4,-4.3],[34,4.2,-4.],[99,4.,-3.9]]
    elif n=='JWN': W=[[0,8.,-8.],[22,7.9,-7.6],[30,7.9,-7.3],[199,7.6,-7.4]]
    elif n=='JWS': W=[[0,9.,-7.],[25,9.,-6.9],[40,7.2,-6.2],[80,6.5,-5.7],[199,6.5,-5.7]]
    elif n=='UPS': W=[[0,6.5,-7.],[25,7.,-7.1],[42,7.3,-7.1],[60,4.8,-4.6],[73,3.5,-3.5],[199,3.4,-3.4]]
    elif hand: W=[[0,w[0],w[1]],[999,w[0],w[1]]]
    else:
        L=cum(Q)[-1]; Q=center(Q,w[0],max(0,L-w[1])); Q[0]=p[0]; L=cum(Q)[-1]; W=widths(Q,w[0],min(w[1],L-4)); assert W,n
        if n=='ISL': pass
    end=None
    if n=='JWX': end=OUT['JWN']['node']; Q[-1]=k.N[end][:2]
    Q=thin(Q); Q[0]=p[0]; g=k.street(nd,Q,end,nm,cls,(1,1,0x11 if cls else 0x01,0,0),W,speed=40 if cls else 25,way=way[0],walk=walk); way[0]+=1
    if not stop: b=bytearray(k.LS[g]); b[3]=0; k.LS[g]=bytes(b)
    OUT[n]=dict(piece=g,node=nd,m=round(float(k.L(g)),1),left=round(float(np.median([a[1] for a in W])),1),right=round(float(np.median([a[2] for a in W])),1),line=np.round(k.P[g],1).tolist())
a=src
for i,P_ in enumerate(PASS):
    k=F.Kit(a); [one(k,n,e) for n,e in P_]; b=dst if i==len(PASS)-1 else TMP+str(i); os.makedirs(b,exist_ok=True); k.save(b,[]); a=b
print(len(k.E),'pieces',len(k.N),'nodes'); json.dump(dict(cuts=CUTS,streets=OUT),open('uc/set9b.json','w'))
for n,v in OUT.items(): print(n,v['piece'],'node',v['node'],v['m'],'m',v['left'],v['right'])
