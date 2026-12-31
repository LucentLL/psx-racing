# uc/lotlink9.py IN_lotplan OUT_lotplan IN_curbopen OUT_curbopen OUT_LIST.tsv : pavement of the photo that our map lacks beside the new streets of the University City lap (12-30), and the openings of the curb that belong to it.
# Opening kind 3 (CityMeshes.CurbOpen.cs): a street without a piece of its own joins, asphalt right through. Old records stay byte for byte.
import sys,numpy as np,subprocess
from shapely.geometry import Polygon
src=open(r'D:\Claude Code\wt\ground\tools\city\lot_tidy.py',encoding='utf-8').read().replace('raise SystemExit("read %d of %d bytes" % (p, len(d)))','pass'); m=type(sys)('lt'); exec(compile(src,'lt','exec'),m.__dict__)
# A: the drive at (6672,12187) on the Harris link. The road's edge there: P0 + t*U, W = away from the road. (t, how far from the edge) along both round corners
P0=np.array((6667.9,12197.1)); U=np.array((.482,-.876)); W=np.array((-.876,-.482)); at=lambda t,d:tuple(P0+U*t+W*d)
CL=[(-1.,.95),(0,1.2),(1,1.7),(1.9,2.35),(2.6,3.05),(3.2,3.85),(3.84,4.85),(4.6,6.)]; CR=[(19.2,6.3),(19.8,5.4),(20.6,4.4),(21.5,3.55),(22.4,2.85),(23.3,2.15),(24.2,1.6),(25.1,1.1),(26.1,.72)]; MID=[(8.5,6.3),(12,6.3),(15.5,6.3)]   # (18:40) the asphalt ends where the opening ends; what lay beyond stood 9 in over the road
LINK=[[[at(-1.,.3)]+[at(*q) for q in CL]+[(6662.7,12187.4),(6659.5,12185.2),(6662.,12178.5),(6666.5,12176.9)]+[at(*q) for q in CR]+[at(26.1,.3)]],
# B: north side of the street at (5798,12784), its end: the drive to the office lot
 [[(5752.4,12807.4),(5761.3,12804.2),(5761.6,12801.4),(5762.6,12799.),(5757.,12801.),(5751.6,12803.2)]],
# C: south side of the restaurant's street (6005,13211): open to the lot between two planters
 [[(5995.3,13216.2),(6001.,13213.),(6000.4,13208.8),(5999.,13205.),(5992.2,13208.8),(5994.6,13212.)]],
# D: the old shopping center's lot behind the street at (5814,11894), with its three planters
 [[(5803.2,11911.3),(5800.,11912.6),(5793.,11911.),(5788.,11906.5),(5779.,11901.5),(5765.,11896.),(5752.5,11895.),(5752.5,11912.),(5757.,11927.),(5751.,11934.),(5751.5,11950.),(5757.5,11956.),(5768.,11953.5),(5785.,11954.),(5792.,11958.),(5792.5,11964.),(5809.,11970.),(5811.6,11968.6),(5810.6,11959.8),(5817.4,11942.6),(5820.,11941.6),(5852.6,11956.6),(5855.,11964.),(5861.,11966.),(5867.5,11957.),(5866.,11950.5),(5851.,11944.),(5838.,11937.6),(5822.,11929.8),(5809.,11926.4),(5806.,11930.),(5804.6,11930.6),(5800.5,11921.)],
  [(5763.5,11932.),(5769.5,11935.5),(5773.,11929.)],[(5762.,11905.5),(5768.5,11919.5),(5770.5,11910.5),(5766.5,11905.8)],[(5798.5,11946.),(5803.,11947.),(5802.8,11941.5),(5799.8,11941.8)]],
# E: J W Clay Boulevard's north leg goes on to the shopping center's cross street, right half with its round corner (18:50)
 [[(5997.3, 13755.3), (6008.8, 13745.4), (6012.6, 13750.3), (6015.6, 13753.6), (6018.6, 13755.3), (6022.3, 13756.0), (6022.3, 13759.5), (6015.0, 13762.0), (6010.0, 13756.0), (6005.8, 13751.3), (5999.4, 13757.3)]]]
# F: the driveway on Tryon northbound (5400,11578), 30 ft wide between its curbs, with the parking lot west of the building behind it (20:05). Our curb face lies at 2.0 to 2.35 m from the road's edge line PT + t*UT
PT=np.array((5398.8,11580.5)); UT=np.array((.676,.737)); UT/=np.hypot(*UT); WT=np.array((UT[1],-UT[0])); at2=lambda t,d:tuple(PT+UT*t+WT*d); sp=lambda x,y:(5393+x*.03,11587-y*.03); s2=lambda x,y:(5388+x*.034286,11554-y*.034286)
FS=[(-9.2,2.5),(-7.4,3.1),(-5.6,4.5),(-4.6,6.4),(-3.7,9.),(-3.1,12.),(-2.8,15.1),(-2.8,19.2),(-2.75,23.1)]; FN=[(6.1,23.2),(5.95,19.3),(6.2,14.9),(6.6,11.3),(6.9,8.6),(7.45,6.4),(8.6,4.5),(9.8,3.3),(11.2,2.55),(12.6,2.1)]; FM=[(-4.25,7.4),(-1.5,7.4),(1.5,7.4),(4.5,7.4)]
LINK.append([[at2(-9.2,1.6)]+[at2(*q) for q in FS]+[sp(*q) for q in((740,850),(800,905),(840,960),(858,1020),(855,1060),(835,1110),(800,1180),(765,1192),(720,1170),(640,1130),(610,1135))]+[s2(*q) for q in((600,180),(500,350),(400,520),(290,740))]
 +[(5396.6,11525.),(5397.2,11522.9),(5399.2,11521.8),(5410.,11521.5),(5412.4,11522.4),(5413.85,11525.2),(5424.2,11545.1),(5425.6,11548.3),(5424.8,11551.),(5424.8,11552.5),(5426.3,11554.9),(5429.6,11557.5),(5432.6,11558.6),(5433.,11561.),(5432.,11563.6)]+[sp(*q) for q in((1230,757),(1160,757),(1100,745),(1050,720),(980,660),(900,590))]+[at2(*q) for q in FN]+[at2(12.6,1.5)]])
def strip(a,b,dp,n=0): 
    a,b=np.array(a),np.array(b); u=(b-a)/np.hypot(*(b-a)); w=np.array((u[1],-u[0]))*(1 if dp>0 else -1); return [a-.5*w,b-.5*w,b+abs(dp)*w,a+abs(dp)*w]
OPEN=[]; K=[(-2.2,.8)]+CL+MID+CR+[(27.2,.54)]   # the round corners as on the photo; the curb round them: kind 4 below
for (t0,d0),(t1,d1) in zip(K,K[1:]): OPEN.append(('drive (6672,12187), round corners as on the photo',[at(t0,-.5),at(t1,-.5),at(t1,d1),at(t0,d0)]))
def side(txt,a,b,dp,inw):   # a to b along the street's edge, inw = a point on the lot's side
    a,b,i=map(np.array,(a,b,inw)); u=(b-a)/np.hypot(*(b-a)); w=np.array((-u[1],u[0])); w=w if (i-a)@w>0 else -w; L=np.hypot(*(b-a)); n=max(1,round(L/3.))
    for q in range(n): p0,p1=a+(b-a)*q/n,a+(b-a)*(q+1)/n; OPEN.append((txt,[p0-.5*w,p1-.5*w,p1+dp*w,p0+dp*w]))
side('street (5798,12784), north side near its end: drive to the office lot',(5752.2,12803.6),(5761.2,12799.9),3.6,(5757,12808))
side('street (6020,13203) west leg, south side: open to the lot',(5995.6,13215.6),(6001.2,13212.5),4.,(5997,13208))
side('street (5814,11894), west side: open to the old lot',(5803.4,11911.8),(5800.2,11919.2),3.4,(5795,11915))
K2=[(-11.,2.35)]+FS[:4]+FM+FN[5:]+[(13.8,2.)]
for (t0,d0),(t1,d1) in zip(K2,K2[1:]):                              # level steps where the edge runs slanted: a slanted strip's paving reached past the corner's concrete (gray triangle on the lawn)
    n9=max(1,int(np.ceil(abs(d1-d0)/.3)))
    for q in range(n9): a9,b9=t0+(t1-t0)*q/n9,t0+(t1-t0)*(q+1)/n9; e9=max(d0+(d1-d0)*q/n9,d0+(d1-d0)*(q+1)/n9); OPEN.append(('driveway on Tryon northbound (5400,11578), round corners as on the photo',[at2(a9,1.),at2(b9,1.),at2(b9,e9),at2(a9,e9)]))
# the round corners themselves (kind 4, CityMeshes.CurbCorners.cs): curb along the first two points, concrete behind it, from the street's walk (2 m) to the drive's own curb (0.6 m)
CORNER=[]
for A,sg in(([(-3.4,.8),(-2.2,.8)]+CL+[(4.95,6.6)],1),([(18.85,6.9)]+CR+[(27.2,.54),(28.4,.5)],1)):
    A=np.array(A); g=np.gradient(A,axis=0); g/=np.hypot(*g.T)[:,None]; n=np.c_[-g[:,1],g[:,0]]; n=n if n[len(n)//2][1]>0 else -n; f=np.r_[0,np.cumsum(np.hypot(*np.diff(A,axis=0).T))]; f/=f[-1]; w=2.-1.4*f if A[0][1]<1 else .6+1.4*f; B=A+n*w[:,None]
    for q in range(len(A)-1): CORNER.append(('drive (6672,12187), round corner as on the photo',[at(*A[q]),at(*A[q+1]),at(*B[q+1]),at(*B[q])]))
for A,sg in(([(-12.4,2.35),(-11.,2.35)]+FS[:5],1),(FN[4:]+[(13.8,2.),(15.2,2.)],-1)):
    A=np.array(A); g=np.gradient(A,axis=0); g/=np.hypot(*g.T)[:,None]; n=np.c_[-g[:,1],g[:,0]]; n=n if n[len(n)//2][0]*sg<0 else -n; f=np.r_[0,np.cumsum(np.hypot(*np.diff(A,axis=0).T))]; f/=f[-1]; w=2.5-1.9*f if sg>0 else .6+2.2*f; B=A+n*w[:,None]
    for q in range(len(A)-1): CORNER.append(('driveway on Tryon northbound (5400,11578), round corner as on the photo',[at2(*A[q]),at2(*A[q+1]),at2(*B[q+1]),at2(*B[q])]))
# ways on a lot where the photo shows cars driving (kind 5): no stall lines, no parked cars. (what, from, to, half width)
WAY=[]
for txt,a,b,h in(('shopping center street behind J W Clay Boulevard',(5994.4,13796.8),(6068.5,13740.4),10.),('drive at (6252,13153)',(6234.,13180.5),(6273.,13129.5),4.6),('driveway on Tryon northbound (5400,11578)',at2(1.6,6.),(5423.,11561.),4.6),('driveway on Tryon northbound, bend',(5425.5,11564.),(5421.3,11550.5),4.6),('driveway on Tryon northbound, lane in the lot',(5421.3,11550.8),(5406.4,11523.),3.1)):
    a,b=np.array(a),np.array(b); u=(b-a)/np.hypot(*(b-a)); w=np.array((-u[1],u[0]))*h; WAY.append((txt,[a-w,b-w,b+w,a+w]))
if __name__=='__main__':
    h,P,M,T=m.read(sys.argv[1]); n=len(P)
    for R in LINK:
        q=[np.array(r,float) for r in R]; g=Polygon(q[0],q[1:]); assert g.is_valid,g; A=lambda r:(r[:,0]*np.roll(r,-1,0)[:,1]-np.roll(r,-1,0)[:,0]*r[:,1]).sum()
        P.append([1,[q[0] if A(q[0])>0 else q[0][::-1]]+[r if A(r)<0 else r[::-1] for r in q[1:]],b'\0']); print(R[0][0],Polygon(q[0]).exterior.is_simple); print('%.0f sq m'%g.area,len(q)-1,'planters')
    m.write(sys.argv[2],h,P,M,T); h2,P2,M2,T2=m.read(sys.argv[2]); assert len(P2)==n+len(LINK) and M2==M and h2==h; print(n,'->',len(P2),'outlines')
    o=open(sys.argv[5],'w',newline='\n'); o.write('place\tkind\tx0\tz0\tx1\tz1\tx2\tz2\tx3\tz3\tnote\n'); [o.write('UC\t3\t%s\t%s\n'%('\t'.join('%.2f\t%.2f'%tuple(p) for p in Q),t)) for t,Q in OPEN]; [o.write('UC\t4\t%s\t%s\n'%('\t'.join('%.2f\t%.2f'%tuple(p) for p in Q),t)) for t,Q in CORNER]; [o.write('UC\t5\t%s\t%s\n'%('\t'.join('%.2f\t%.2f'%tuple(p) for p in Q),t)) for t,Q in WAY]; o.close()
    print(subprocess.run(['py','-3','addshut.py',sys.argv[3],sys.argv[4],sys.argv[5]],capture_output=True,text=True).stdout)
