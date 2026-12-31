# frames.py : the middle line a road is read along. A number = the chain of the city file that starts with that piece (metre 0 = its start). A name = a street MEDIANS traces: from_medians/chains/<name>_way.json, his smoothed middle line, metre 0 = start of its first piece, 100 m of straight run-in at both ends (metres -100 on)
import json,os,numpy as np,roadline as RL
WAY='C:/Users/mcgee/PSXWork/batch1/from_medians/chains/%s_way.json'; CITY='C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'
def way(c,name,EXT=100.):
    from scipy.ndimage import uniform_filter1d as UF; from shapely.geometry import LineString,Point; from shapely.ops import unary_union
    f='tmp/frame_%s.npy'%name
    if name.startswith('al_'):   # a side leg by a line of my own (tmp/ownways.json), metre 0 = its start
        P=np.array(json.load(open('tmp/ownways.json'))[name],float); a=P[0]-P[1]; a/=np.hypot(*a); P=np.r_[[P[0]+a*EXT],P]; k=RL.cum(P); m=np.arange(0,k[-1],.5); X=RL.at(P,k,m); return np.c_[[UF(X[:,j],41,mode='nearest') for j in(0,1)]].T
    if name.startswith('gl_'):   # a side leg by GROUND's line (from_ground/albemarle_legs_lines.json, number in the list), metre 0 = start of his line
        P=np.array(json.load(open('tmp/gl_lines.json'))[int(name[3:])]['P'],float); a=P[0]-P[1]; a/=np.hypot(*a); P=np.r_[[P[0]+a*EXT],P]; k=RL.cum(P); m=np.arange(0,k[-1],.5); X=RL.at(P,k,m); return np.c_[[UF(X[:,j],21,mode='nearest') for j in(0,1)]].T
    if os.path.exists(f): return np.load(f)
    E=c.E; L_=json.load(open('tmp/ownlegs.json')) if os.path.exists('tmp/ownlegs.json') else {}; W=L_[name] if name in L_ else json.load(open(WAY%name));   # legs of my own as city pieces: tmp/ownlegs.json
    Pt=lambda e:np.asarray(E[e]['pts'],float)[:,:2]; use=set(); P=[]
    for i,k in W:
        if i in use: continue
        use.add(i); P.append(Pt(i)[::k])
    P=np.concatenate(P); P=P[np.r_[True,np.hypot(*np.diff(P,axis=0).T)>.05]]; s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; t=np.arange(0,s[-1],1.); X=np.c_[np.interp(t,s,P[:,0]),np.interp(t,s,P[:,1])]; T=np.gradient(X,axis=0); T/=np.maximum(np.hypot(*T.T),1e-9)[:,None]
    ow={i for i,k in W if E[i]['oneway']}; names={E[i]['name'] for i,k in W}; o=np.zeros(len(X))
    if ow:   # one half of a divided street: the middle line runs between the halves
        tw=[LineString(Pt(i)) for i,e in enumerate(E) if e['oneway'] and e['name'] in names and i not in ow and len(e['pts'])>1]; own=unary_union([LineString(Pt(i)) for i in ow])
        for j in range(len(X)):
            if own.distance(Point(X[j]))>.5: continue
            N=np.array([-T[j,1],T[j,0]]); r=LineString([X[j]-N*34,X[j]+N*34]); b=None
            for l in tw:
                k=r.intersection(l)
                for g in getattr(k,'geoms',[k]):
                    if g.geom_type=='Point' and not g.is_empty: v=float((np.array(g.coords[0])-X[j])@N); b=v if b is None or abs(v)<abs(b) else b
            o[j]=(b or 0)/2 if b is not None else np.nan
        k=np.arange(len(o)); g=~np.isnan(o); o=UF(np.interp(k,k[g],o[g]),41,mode='nearest') if g.any() else np.zeros(len(o))   # no other half near = a one-way street, its own line is the middle
    X=X+np.c_[-T[:,1],T[:,0]]*o[:,None]; a=X[0]-X[15]; a/=np.hypot(*a); b=X[-1]-X[-16]; b/=np.hypot(*b); q=np.arange(1,int(EXT)+1.)[:,None]; X=np.r_[(X[0]+a*q)[::-1],X,X[-1]+b*q]
    l=np.r_[0,np.cumsum(np.hypot(*np.diff(X,axis=0).T))]; t=np.arange(0,l[-1],.5); X=np.c_[np.interp(t,l,X[:,0]),np.interp(t,l,X[:,1])]; X=np.c_[[UF(X[:,j],61,mode='nearest') for j in(0,1)]].T; np.save(f,X); return X
def line(c,CH,P,name):
    if str(name).lstrip('-').isdigit(): h=next(h for h in CH if h[0][0]==int(name)); Q,_=RL.line(P,h); return Q,RL.cum(Q)
    X=way(c,name); return X,np.arange(len(X))*.5-100.   # his metre counts samples of half a metre
