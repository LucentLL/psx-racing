# uc/ruledrives.py DATA : who puts the lowered curbs along each race lap: the survey's mouths placed by rule (flag 1: the paving fronts the street over more than 60 ft), mouths where the paving really narrows to the street, the lots' own rule (every lot gets a way in) and the map's entrances. The 27 false ones are looked up among them.
import sys,csv,struct,numpy as np,collections; sys.path.insert(0,'uc'); import streetfile as F
from scipy.spatial import cKDTree
D=sys.argv[1]; k=F.Kit(D); src=open(r'D:\Claude Code\wt\ground\tools\city\lot_tidy.py',encoding='utf-8').read(); m=type(sys)('lt'); exec(compile(src,'lt','exec'),m.__dict__); h0,P,M,Tr=m.read(D+'/CityPlan/charlotte_lotplan.bytes')
def at(e,s,side,off=None):
    Q=np.asarray(k.P[e],float); L=np.r_[0,np.cumsum(np.hypot(*np.diff(Q,axis=0).T))]; s=min(max(s,0),L[-1]); i=min(len(Q)-2,int(np.searchsorted(L,s,'right')-1)); u=(Q[i+1]-Q[i])/max(1e-9,L[i+1]-L[i]); return Q[i]+u*(s-L[i])+np.array([-u[1],u[0]])*side*(off if off else 8.)
A=[]
for j,x in enumerate(M): A.append((*at(x[1],x[2],x[3]),'survey, placed by rule' if x[8]&1 else 'survey, real mouth',j))
b=k.S[b'LENT']; n,=struct.unpack_from('<i',b,0)
for i in range(n): e,s,sd,hf=struct.unpack_from('<ifbf',b,4+13*i); A.append((*at(e,s,sd),'entrance of the map',i))
q=open('C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_lotentga.bytes','rb').read(); p=72; n,=struct.unpack_from('<i',q,p); p+=4+13*n; n,=struct.unpack_from('<i',q,p); p+=4+40*n; n,=struct.unpack_from('<i',q,p); p+=4+33*n; n,=struct.unpack_from('<i',q,p); W=np.frombuffer(q[p+4:p+4+24*n],'<f4').reshape(-1,6)
for i,w in enumerate(W): A.append((float(w[0]),float(w[1]),"lots' rule: every lot a way in",i))
X=np.array([a[:2] for a in A]); K=cKDTree(X)
if __name__=='__main__':
    print('mouths in the plan',len(M),'placed by rule',sum(x[8]&1 for x in M)); C=collections.Counter()
    for r in csv.DictReader(open('uc/curbshut_uc.tsv'),delimiter='\t'):
        g=np.array([float(r[a]) for a in('x0','z0','x1','z1')]).reshape(2,2); c=g.mean(0); near=sorted((np.hypot(*(X[i]-c)),A[i][2],A[i][3]) for i in K.query_ball_point(c,14)); C[near[0][1] if near else 'nothing found']+=1; print(c.round(0),r['note'].split(':')[0],[(round(d,1),w,i) for d,w,i in near[:3]])
    print(dict(C))
    for lap in('c7','c2','i485west'):
        L=np.load('uc/lap_%s.npy'%lap)[:,:2]; T=cKDTree(L); near=[a for a,d in zip(A,T.query(X)[0]) if d<18]; print(lap,'%.1f km'%(np.hypot(*np.diff(L,axis=0).T).sum()/1000),dict(collections.Counter(a[2] for a in near)))
