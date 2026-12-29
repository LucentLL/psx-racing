# edge_town.py <dump> : Main Street as BUILT against what was read off the photo: road edge (curb face or pavement edge) and the outline of every opening, a point every 2 m / 1 m; white and yellow paint against the photo's own paint
import sys; AR=sys.argv[:]; sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *; import soup,shapely,trace_main as D; from shapely.ops import unary_union
from scipy.ndimage import gaussian_filter1d
G=soup.read(AR[1]); P=[]
for (n,m),t in G.items():
    if n.startswith('SideRoad_W') and any(k in m for k in('SideAsphalt','Gutter','SideGravel')): q=t[soup.up(t)][:,:,[0,2]]; tt,_=toY(q.mean(1)); P+=[shapely.Polygon(x) for x in q[(tt>6190)&(tt<7760)]]
U=unary_union([p.buffer(.012) for p in P]); B=U.boundary; shapely.prepare(B); al=[]; al2=[]
op={1:[],-1:[]}
for k,(s,p) in D.ARMS.items(): t=[x[0] for x in p if abs(x[1])<9]; op[s].append((min(t)-1.5,max(t)+1.5))
for nm,s in (('CL',-1),('PR',1)):
    t=np.arange(6208.,7744.,2.); t=t[[not any(a<x<b for a,b in op[s]) for x in t]]; v=np.interp(t,*np.array(getattr(D,nm),float).T); d=shapely.distance(B,shapely.points(Yf(t,v)))
    for w,k in (('first 80 m, where the road moves over from the old line',t<6286),('from there on',t>=6286)):
        q=d[k]; bad=q>.61; print('%s side, %s: %d places, within 2 ft %.1f %%, over 3 ft %d, most %.2f m at %d; over 2 ft at'%({-1:'left',1:'right'}[s],w,k.sum(),(~bad).mean()*100,(q>.914).sum(),q.max(),t[k][q.argmax()]),sorted({int(x//10*10) for x in t[k][bad]})[:14])
    al+=list(d[t>=6286])
AU=unary_union([shapely.make_valid(shapely.Polygon(p)).buffer(.3) for s,p in D.ARMS.values()]).boundary      # where two openings run into one another there is no edge between them
for k,(s,p) in D.ARMS.items():
    p=np.array(p,float); l=shapely.LineString(p); n=max(2,int(l.length)); x=np.array([shapely.line_interpolate_point(l,i*l.length/n).coords[0] for i in range(n+1)]); x=x[(abs(x[:,1])<15)&(abs(x[:,1])>abs(np.interp(x[:,0],*np.array(D.CL if s<0 else D.PR,float).T))+.6)]
    x=x[shapely.distance(AU,shapely.points(x))<.7]
    if len(x)<2: continue
    d=shapely.distance(B,shapely.points(np.array([Yf(np.array([a]),b)[0] for a,b in x]))); al2+=list(d); print('   %-20s %3d places, within 2 ft %3.0f %%, most %.2f m'%(k,len(x),(d<=.61).mean()*100,d.max()))
a=np.array(al);b=np.array(al2); print('ALL: road edge %.1f %% within 2 ft, %.1f %% within 3 ft; openings %.1f %% within 2 ft, %.1f %% within 3 ft'%tuple(x*100 for x in((a<=.61).mean(),(a<=.914).mean(),(b<=.61).mean(),(b<=.914).mean())))
tt=np.arange(6200.,7756.,.25); vv=np.arange(-14,14,.05); C=Yf(tt,0.); N=np.stack([np.interp(tt,YT,YN[:,j]) for j in (0,1)],1); I_=ST.sample(st,C[:,None,0]+N[:,None,0]*vv[None]+SHF[0],C[:,None,1]+N[:,None,1]*vv[None]+SHF[1],12).astype(float)
q=np.concatenate([t for (n,m),t in G.items() if n.startswith('SideRoad_W') and 'SidePaint' in m]); c=q.mean(1)[:,[0,2]]; ar=np.linalg.norm(np.cross(q[:,1]-q[:,0],q[:,2]-q[:,0]),axis=1)/2; t_,v_=toY(c); k=np.arange(-14,15)
for nm,W_,sel in (('white',I_.min(2),np.abs(v_)>.5),('yellow',I_[:,:,0]-I_[:,:,2]*.9,np.abs(v_)<=.5)):
    g=gaussian_filter1d(W_,1.2,axis=1)-gaussian_filter1d(W_,10.,axis=1); s=sel&(t_>6286)&(t_<7744)&(np.abs(v_)<12.5); i=np.clip(((t_[s]-tt[0])/.25).round().astype(int),0,len(tt)-1); j=np.clip(((v_[s]-vv[0])/.05).round().astype(int)[:,None]+k,0,len(vv)-1); h=g[i[:,None],j]; b_=np.abs(k[h.argmax(1)]*.05); f=h.max(1)>5; w=ar[s]
    print('%s paint: %.0f m2, found on the photo for %.0f %%; there it lies off by %.2f m in the middle, %.2f at 95 %%'%(nm,w.sum(),100*w[f].sum()/max(w.sum(),1e-6),np.median(b_[f]),np.percentile(b_[f],95)))
