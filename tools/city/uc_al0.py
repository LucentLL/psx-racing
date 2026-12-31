# uc/al0.py DATA_IN DATA_OUT : the public side streets of Albemarle Road, 800 to 4,004 m, that the game lacks (state road list for line and name, survey for width, terrain for height); a link across where the median is open
import os,sys,pickle; os.environ['OWEND']='4300'; sys.path[:0]=['uc','.']; import ow,numpy as np,streetfile as F,shapely,importlib.util as iu; from streetfile import at,cum; from shapely.geometry import LineString,Point,box; from dem import dem
def ground(Q,h0):
    L=cum(Q)[-1]; nq=max(2,int(round(L/10))+1); t=np.linspace(0,L,nq); s=np.arange(0,L+.01,1.); g=np.array([float(dem(*at(Q,x))) for x in s]); g=np.convolve(np.pad(g,6,'edge'),np.ones(13)/13,'valid'); g=np.interp(t,s,g); y=g+(h0-g[0])*np.clip(1-t/25,0,1); dt=np.abs(t[:,None]-t[None,:]); u=(y[None,:]-.12*dt).max(1); return np.minimum(u,(u[None,:]+.12*dt).min(1)),g
S=[('Point Lake Dr','N',2831,1),('Dooley Dr','S',3268,1),('Kinghurst Dr','N',3390,0),('Martin Lake Rd','N',3498,1),('Mallard Dr','N',3672,1),('Mallard Dr South','S',3670,0),('Lynton Bv','S',3950,1)]; HW={'Dockside Dr':2.9}; TWO={'Lynton Bv':2.2}   # widths read off the photo where the survey has no pavement; two one-way lanes with grass between
FULL={'Dr':'Drive','Rd':'Road','Bv':'Boulevard'}; nice=lambda n:' '.join(FULL.get(w,w) for w in n.split())
A,G=pickle.load(open('C:/Users/mcgee/PSXWork/ground/ncdot/clt.pkl','rb')); X=ow.xy(np.c_[np.arange(800,4005,10.),np.full(321,7.5)]); road=LineString(X); bx=box(*road.bounds).buffer(700)
_s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/pc152/trace/survey.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV); PV=[g for g,t in SV.load('C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg','Impervious_RightOfWay',*bx.bounds,('subtheme',)) if t=='Edge-of-Pavement']; T=shapely.STRtree(PV)
k=F.Kit(sys.argv[1]); al=[i for i,e in enumerate(k.E) if e[3]==4 and str(k.names[e[2]]).startswith('Albemarle')]; NEW=[]
def cutat(line,half):   # the carriageway cut where the street's line meets it; a node within 6 m is taken
    best=None
    for e in al:
        p=LineString(k.P[e]); x=p.intersection(line)
        if x.is_empty: continue
        x=x if x.geom_type=='Point' else x.centroid; y=ow.sy([(x.x,x.y)])[0]
        if (y[1]>8)==(half=='N'): best=(e,p.project(x))
    e,s=best; L=k.L(e)
    if s<6: return k.E[e][0]
    if s>L-6: return k.E[e][1]
    n,f=k.split(e,float(s)); al.append(f); return n
for nm,sd,st,link in S:
    C=[]
    for a,g in zip(A,G):
        if a['StreetName']!=nm: continue
        for p in g:
            for q in(p,p[::-1]):
                z=ow.sy([q[0]])[0]
                if np.isfinite(z[0]) and abs(z[0]-st)<8 and abs(z[1]-8)<16 and LineString(q).length>60: C.append(np.asarray(q,float))
    if nm in TWO:   # the two lanes of the state list, each to its end, joined there
        Q=[]
        for a,g in zip(A,G):
            if a['StreetName']==nm and a['TravelDirection']=='One-way':
                for p in g: Q.append((a['Direction'],LineString(p)))
        from shapely.ops import linemerge
        P_=[]
        for d in('OO','OI'):
            z=linemerge([l for q_,l in Q if q_==d]); z=max(getattr(z,'geoms',[z]),key=lambda l:l.length); c=np.array(z.coords); y0=[ow.sy([c[w]])[0] for w in(0,-1)]; w=0 if np.isfinite(y0[0][0]) and abs(y0[0][1]-8)<16 and abs(y0[0][0]-st)<8 else -1; P_.append(c if w==0 else c[::-1])
        base=P_[0]; u=base[0]-at(base,min(25.,cum(base)[-1])); u/=np.hypot(*u); ln=LineString(np.vstack([base[0]+u*45,base])); n=cutat(ln,sd); m=cutat(ln,'S' if sd=='N' else 'N') if link else None; LL=min(170.,min(cum(p)[-1] for p in P_)-2); r=[]
        h=[k.H[i][0][0 if e[0]==n else -1]/100. for i,e in enumerate(k.E) if n in e[:2] and i in k.H]; hy=None
        for w,p in enumerate(P_):
            pts=[np.array(k.N[n][:2])]+[at(p,x) for x in np.arange(9.,LL-12,6.)]+[at(p,LL)]; end=k.node(at(p,LL),0); pts=np.asarray(LineString(pts).simplify(.12).coords); a_,b_=(n,end) if w==0 else (end,n); pts=pts if w==0 else pts[::-1]; hw=TWO[nm]
            f=k.street(a_,[tuple(x) for x in pts],b_,nice(nm),0,(1,0,0,0,0),[[0,hw,hw],[LL,hw,hw]],oneway=True,speed=25,way=4200000700+len(NEW)+w,walk=(0,0)); Pp=k.P[f] if w==0 else k.P[f][::-1]; y,gr=ground(Pp,float(np.mean(h)))
            if hy is None: hy=y[-1]
            k.H[f]=(np.round(100*(y if w==0 else y[::-1])).astype(int),[]); r.append(f); print('%-18s lane %d, piece %d, %.0f m, %.1f m wide, over ground %.1f to %.1f m'%(nice(nm),w,f,k.L(f),2*hw,(y-gr).min(),(y-gr).max()))
        if link:
            g=k.street(n,[tuple(k.N[n][:2]),tuple(k.N[m][:2])],m,nice(nm),0,(1,1,0x01,0,0),[[0,4.5,4.5],[30,4.5,4.5]],speed=25,way=4200000750+len(NEW),walk=(0,0)); h2=[k.H[i][0][0 if e[0]==m else -1]/100. for i,e in enumerate(k.E) if m in e[:2] and i in k.H]; nq=max(2,int(round(k.L(g)/10))+1); k.H[g]=(np.round(100*np.linspace(float(np.mean(h)),float(np.mean(h2)),nq)).astype(int),[]); r.append(g)
        NEW+=r; continue
    q=max(C,key=lambda q:LineString(q).length)
    def width(l2):
        W=[]
        for s in np.arange(28,l2.length-6,10.):
            c=np.array(l2.interpolate(s).coords[0]); t=np.array(l2.interpolate(s+1).coords[0])-np.array(l2.interpolate(s-1).coords[0]); t/=np.hypot(*t); o=np.array([-t[1],t[0]]); x=LineString([c-o*14,c+o*14]); z=[g for j in T.query(x,predicate='intersects') for g in getattr(x.intersection(PV[j]),'geoms',[x.intersection(PV[j])]) if g.geom_type=='LineString']
            if z:
                y=[float((np.array(p)-c)@o) for g in z for p in g.coords]; a_,b_=max(y),-min(y)
                if 2<a_<9 and 2<b_<9: W.append((s,a_,b_))
        return W
    w0=width(LineString(q))
    if w0:   # the state's line is moved into the middle of the survey's pavement
        w0=np.array(w0); md=(np.median(w0[:,1])-np.median(w0[:,2]))/2
        if abs(md)>.1: q=np.asarray(LineString(q).offset_curve(md).coords); print('   %s: line moved %.2f m to the middle of its pavement'%(nm,md))
    u=q[0]-at(q,min(25.,cum(q)[-1])); u/=np.hypot(*u); ln=LineString(np.vstack([q[0]+u*45,q])); n=cutat(ln,sd); m=cutat(ln,'S' if sd=='N' else 'N') if link else None
    v=np.array(k.N[n][:2]); s_=ln.project(Point(v)); L=ln.length; pts=[v]+[np.array(ln.interpolate(s).coords[0]) for s in np.arange(s_+8,L-3,8.)]+[q[-1]]; pts=np.asarray(LineString(pts).simplify(.15).coords); off=ln.distance(Point(v))
    W=[]   # width from the survey, every 10 m from 25 m on
    l2=LineString(pts)
    for s in np.arange(28,l2.length-6,10.):
        c=np.array(l2.interpolate(s).coords[0]); t=np.array(l2.interpolate(s+1).coords[0])-np.array(l2.interpolate(s-1).coords[0]); t/=np.hypot(*t); o=np.array([-t[1],t[0]]); x=LineString([c-o*14,c+o*14]); z=[g for j in T.query(x,predicate='intersects') for g in getattr(x.intersection(PV[j]),'geoms',[x.intersection(PV[j])]) if g.geom_type=='LineString']
        if z:
            y=[float((np.array(p)-c)@o) for g in z for p in g.coords]; a_,b_=max(y),-min(y)
            if 2<a_<9 and 2<b_<9: W.append((s,a_,b_))
    if W: w=np.array(W); mid=(np.median(w[:,1])-np.median(w[:,2]))/2; hw=(np.median(w[:,1])+np.median(w[:,2]))/2
    else: mid,hw=0.,HW.get(nm,4.)
    sides=[[0,hw+mid,hw-mid],[l2.length,hw+mid,hw-mid]]; f=k.street(n,[tuple(p) for p in pts],None,nice(nm),0,(1,1,0x01,0,0),sides,speed=25,way=4200000700+len(NEW),walk=(0,0)); h=[k.H[i][0][0 if e[0]==n else -1]/100. for i,e in enumerate(k.E) if n in e[:2] and i in k.H]; y,gr=ground(k.P[f],float(np.mean(h))); k.H[f]=(np.round(100*y).astype(int),[]); r=[f]
    if link:
        g=k.street(n,[tuple(k.N[n][:2]),tuple(k.N[m][:2])],m,nice(nm),0,(1,1,0x01,0,0),[[0,4.5,4.5],[30,4.5,4.5]],speed=25,way=4200000750+len(NEW),walk=(0,0)); h2=[k.H[i][0][0 if e[0]==m else -1]/100. for i,e in enumerate(k.E) if m in e[:2] and i in k.H]; nq=max(2,int(round(k.L(g)/10))+1); k.H[g]=(np.round(100*np.linspace(float(np.mean(h)),float(np.mean(h2)),nq)).astype(int),[]); r.append(g)
    NEW+=r; print('%-18s %s at s %.0f: node %d%s, %.0f m, %.1f m wide (%d readings, off the line %.1f), side jump %.2f m, height over ground %.1f to %.1f m'%(nice(nm),sd,ow.sy([v])[0][0],n,' to %d'%m if link else '',k.L(f),2*hw,len(W),mid,off,(y-gr).min(),(y-gr).max()))
k.save(sys.argv[2],[]); import json; json.dump(NEW,open('uc/ow117/al_new.json','w')); print(NEW)
