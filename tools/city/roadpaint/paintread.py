# paintread.py READ.json OUT.json : paint read straight from the photo zooms (paintover.py at 16 px per metre) as strips in world metres. READ = {chain, dump, roads:[along, against], zooms:{name:[metre at the left edge, y of the top, metres left of the chain there, px per metre]}, lines:[[road 0|1|-1, kind, style, color, width, [[zoom,x,y],...]]], arrows:[[road, style, [zoom,x,y]]]}
import sys,json,pickle; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']
import street as St,numpy as np,roadline as RL; from scipy.spatial import cKDTree; from scipy.interpolate import make_smoothing_spline as SS,PchipInterpolator as PC
R=json.load(open(A[0])); c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); h=next(h for h in CH if h[0][0]==R['chain']); Q,_=RL.line(P,h); K=RL.cum(Q)
gg=np.arange(0,K[-1]+1e-6,1.); MM=RL.at(Q,K,gg); TT=RL.at(Q,K,np.clip(gg+15,0,K[-1]))-RL.at(Q,K,np.clip(gg-15,0,K[-1])); TT/=np.hypot(*TT.T)[:,None]+1e-9; NN=np.c_[-TT[:,1],TT[:,0]]
D={d['name']:d for d in pickle.load(open(R['dump'],'rb'))}; RD=[D[n] for n in R['roads']]; TR=[cKDTree(d['M']) for d in RD]
def so(z,x,y): s0,y0,hi,px=R['zooms'][z]; return s0+x/px,hi-(y-y0)/px
def w(s,o): s=np.asarray(s,float); o=np.asarray(o,float); f=lambda V:np.c_[np.interp(s,gg,V[:,0]),np.interp(s,gg,V[:,1])]; return f(MM)+f(NN)*o[:,None]
JO=R.get('join')   # [metre, length, metres to the left]: there the whole cross-section lies that far beside the photo, as today's game has it, and runs over to the photo's place
def w_(s,o): s=np.asarray(s,float); u=np.clip((s-JO[0])/JO[1],0,1) if JO else 1.; return w(s,np.asarray(o,float)+(JO[2]*(1-u)**2*(1+2*u) if JO else 0.))
O=[]
for r,kd,st,co,wd,p in R['lines']:
    q=np.array([so(*u) for u in p]); 
    if len(q)>=6: q=q[np.argsort(q[:,0],kind='stable')]; q=q[np.r_[True,np.diff(q[:,0])>.3]]
    m=np.unique(np.r_[np.arange(np.ceil(q[0,0]),q[-1,0]),q[0,0],q[-1,0]]) if q[-1,0]-q[0,0]>2 else None
    if m is None or kd in('yellow hatching','mouth line'): X=w_(q[:,0],q[:,1])
    elif len(q)>=6: X=w_(m,SS(q[:,0],q[:,1],lam=250)(m))   # the reading is good to a pixel or two: a line runs smoothly through it
    else: X=w_(m,(PC(q[:,0],q[:,1])(m) if kd!='strip beside the turn lane' else np.interp(m,q[:,0],q[:,1])))
    if r==1: X=X[::-1]
    d,t=(RD[r],TR[r]) if r>=0 else (RD[0],TR[0]); k=t.query(X[[0,-1]])[1]; O.append(dict(road=R['roads'][r] if r>=0 else 'read on the photo',kind=kd,style=st,col=co,width=wd,from_m=int(min(k)),to_m=int(max(k)),pts=np.round(X,2).tolist()))
    if len(q)>=6: e=np.abs(SS(q[:,0],q[:,1],lam=250)(q[:,0])-q[:,1]); print(kd,r,round(q[0,0],1),round(q[-1,0],1),'off the reading, m: median %.2f most %.2f'%(np.median(e),e.max()))
for r,st,u in R['arrows']:
    s,o=so(*u); X=w_([s],[o])[0]; k=int(TR[r].query(X)[1]); O.append(dict(road=R['roads'][r],kind='arrow',style=st,col='w',width=0,from_m=k,to_m=k,pts=[np.round(X,2).tolist()],dir=np.round(RD[r]['T'][k],4).tolist()))
json.dump(O,open(A[1],'w')); print(len(O),'pieces')
