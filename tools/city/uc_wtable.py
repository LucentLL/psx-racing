# uc/wtable.py DATA TILES OUT.txt : for the lap's 21 new streets: width drawn in the tiles (curb to curb, asphalt with gutter) beside the width read from the photo
import sys; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\wt\ground\tools\city',r'D:\Claude Code\scratch_1224\ground\x144']
import streetfile as F,numpy as np,seat,json
D,T,O=sys.argv[1:4]; k=F.Kit(D); S=json.load(open('uc/set9b.json'))['streets']; W={}
for l in open('uc/photo_widths9.tsv',encoding='utf-8'):
    if l[0]!='#' and l.strip(): n,*v=l.split('\t'); W.setdefault(n,[]).append([float(q) for q in v])
PH={'CLARK':[(28,37.5),(55,37.5)],'C':[(18,29),(24,29.5)],'WEST':[(28,40),(55,39.5)],'SOU':[(28,33),(55,33),(110,39)],'JWN':[(28,50.5)],'JWS':[(28,50.5),(55,44)],'ISL':[(28,57)],'UPS':[(28,46),(55,36)]}
ST={'HAMP':(28,42,55,90),'LEG':(16,22),'NE':(40,50,62),'NST':(18,30,40,50),'DEP':(18,28,55,75),'OLD':(18,),'EXEC':(28,55,70),'B':(14,28,55,70),'DRV':(14,28,40,55),'EX3':(16,28,40),'EX2':(14,22,30),'A':(28,40,55)}
o=[]
for n,v in S.items():
    if n=='JWX': continue
    e=v['piece']; P=k.P[e]; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; Q=PH.get(n) or [(s,float(np.interp(s,*np.array(W[n])[:,[0,1]].T)+np.interp(s,*np.array(W[n])[:,[0,2]].T))) for s in ST[n]]
    for s,ph in Q:
        if s>c[-1]-2: continue
        p=np.array([np.interp(s,c,P[:,0]),np.interp(s,c,P[:,1])]); q=np.array([np.interp(s+1,c,P[:,0]),np.interp(s+1,c,P[:,1])]); u=(q-p)/np.hypot(*(q-p)); L=np.array([-u[1],u[0]])
        V,C,M,U,X,nn=seat.scene([T],p[0],p[1],20); A=V[M==1][:,:,[0,2]]; f=lambda m,w:m[:,0]*w[:,1]-m[:,1]*w[:,0]
        def ins(x):
            a,b,cc=A[:,0]-x,A[:,1]-x,A[:,2]-x; d1,d2,d3=f(a,b),f(b,cc),f(cc,a); return (((d1>=0)&(d2>=0)&(d3>=0))|((d1<=0)&(d2<=0)&(d3<=0))).any()
        r=[]
        for sg in(1,-1):
            t=0.
            while t<16 and (ins(p+L*sg*(t+.1)) or ins(p+L*sg*(t+.35))): t+=.1
            r.append(t/.3048)
        o.append('%s\t%d\t%.0f\t%.0f\t%.0f\t%s'%(n,e,s/.3048,ph,sum(r),'open side' if max(r)>50 else '%+.1f'%(sum(r)-ph)))
open(O,'w',newline='\n').write('street\tpiece\tft from the race road\tphoto ft\ttiles ft\tdifference\n'+'\n'.join(o)+'\n'); print('\n'.join(o))
