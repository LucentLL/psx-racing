# uc/oldmouths.py DATA DRIVES.json S0 S1 : ways into lots along the traced street that the photo's driveway list does not have
import sys,struct,json,os,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/wt/ground/tools/city']; os.environ.setdefault('OWEND','4300'); import lots9 as L,streetfile as F,ow; from streetfile import at; from shapely.geometry import LineString,Polygon,Point
D,J,a,b=sys.argv[1],sys.argv[2],float(sys.argv[3]),float(sys.argv[4]); h,P,rest=L.read(open(D+'/CityPlan/charlotte_lotplan.bytes','rb').read()); k=F.Kit(D); DV=[ow.sy([d['foot']])[0] for d in json.load(open(J))]; f='<iifbffffB'; z=struct.calcsize(f); n,=struct.unpack_from('<i',rest,0); O=[]
for i in range(n):
    r=struct.unpack_from(f,rest,4+i*z); e=r[1]
    if not k.E[e][3]==ow.CLS: continue
    Pe=k.P[e]; ln=LineString(Pe).length; s=min(max(r[2],1.),ln-1.); v=np.array(at(Pe,s)); t=np.array(at(Pe,min(s+1,ln)))-np.array(at(Pe,max(s-1,0))); t/=np.hypot(*t); q=v+np.array([-t[1],t[0]])*r[3]*r[5]; m=ow.sy([q])[0]
    if not(np.isfinite(m).all() and a<m[0]<b): continue
    w=min((abs(d[0]-m[0]) for d in DV if abs(d[1]-m[1])<(8 if os.environ.get("OWROAD")=="tryon" else 14)),default=999)
    if w>.5: O.append((i,r[0],e,round(m[0],1),round(m[1],1),round(r[4],1),round(w,1),r[8]))
for o in sorted(O,key=lambda o:o[3]): print('mouth %d lot %d piece %d  s %.1f y %.1f half %.1f  next driveway %.1f m, kind %d'%o)
print(len(O),'old ways in, of them over 6 m from a driveway of the photo',sum(o[6]>6 for o in O))
