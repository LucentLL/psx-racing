# paintdown.py <in.json> <out.json> : every painted face onto the pavement it lies on: faces that bridge a bend of the surface are split until every part of them is 4 to 20 mm over it; what lies on no pavement (a walk, a curb, grass) goes
import sys,json,numpy as np,soup
d=json.load(open(sys.argv[1])); tri=lambda p: np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)
S=soup.Top(np.concatenate([tri(p) for p in d['parts'] if p['m'] in('asphalt','gutter','gravel','sand')])); A=soup.Top(np.concatenate([tri(p) for p in d['parts'] if p['m'] in('walk','curb','ramp','verge','floor','median','concrete')])); W=np.array([[1,0,0],[0,1,0],[0,0,1],[.5,.5,0],[0,.5,.5],[.5,0,.5],[1/3]*3]); UP=.012; ns=nd=0
def state(t):      # 0 lies well, 1 wants splitting, 2 nowhere on pavement
    q=np.einsum('sk,nkj->nsj',W,t); y,_=S.at(q[:,:,[0,2]].reshape(-1,2)); a,_=A.at(q[:,:,[0,2]].reshape(-1,2)); y=y.reshape(-1,7); a=a.reshape(-1,7); on=(y>-1e8)&(a<y+.03); g=q[:,:,1]-y; good=on&(g>.004)&(g<.020); return np.where(good.all(1),0,np.where(~on[:,6]&(on.sum(1)<4),2,1))
for p in d['parts']:
    if p['m'] not in('white','yellow') or not p['t']: continue
    t=tri(p); u=np.array(p['u'],float).reshape(-1,2)[np.array(p['t'])].reshape(-1,3,2); s=state(t); out=[t[s==0]]; ou=[u[s==0]]; t,u=t[s>0],u[s>0]; ns+=len(t); n0=len(t)
    for it in range(9):
        if not len(t): break
        e=np.linalg.norm(t[:,[1,2,0]]-t,axis=2); k=e.argmax(1); r=np.arange(len(t)); a,b,c=t[r,k],t[r,(k+1)%3],t[r,(k+2)%3]; ua,ub,uc=u[r,k],u[r,(k+1)%3],u[r,(k+2)%3]; m,um=(a+b)/2,(ua+ub)/2; small=e.max(1)<.22; z=small if it else np.zeros(len(t),bool)
        T=np.concatenate([np.stack([a,m,c],1)[~z],np.stack([m,b,c],1)[~z],t[z]]); U=np.concatenate([np.stack([ua,um,uc],1)[~z],np.stack([um,ub,uc],1)[~z],u[z]])
        y,_=S.at(T[:,:,[0,2]].reshape(-1,2)); y=y.reshape(-1,3); T[:,:,1]=np.where(y>-1e8,y+UP,T[:,:,1]); s=state(T); last=(np.linalg.norm(T[:,[1,2,0]]-T,axis=2).max(1)<.22)|(it==8); q=np.einsum('nkj->nj',T)/3; yc,_=S.at(q[:,[0,2]]); ac,_=A.at(q[:,[0,2]]); on=(yc>-1e8)&(ac<yc+.03)&(y>-1e8).all(1); keep=(s==0)|(last&on); out.append(T[keep]); ou.append(U[keep]); go=~keep&~last; nd+=int((last&~on).sum()); t,u=T[go],U[go]
    t=np.concatenate(out); u=np.concatenate(ou); p['v']=[round(float(x),4) for x in t.ravel()]; p['u']=[round(float(x),5) for x in u.ravel()]; p['t']=list(range(len(t)*3))
json.dump(d,open(sys.argv[2],'w'),separators=(',',':')); print('paint: %d faces split, %d small ones off the pavement gone, now %d'%(ns,nd,sum(len(p['t'])//3 for p in d['parts'] if p['m'] in('white','yellow'))))
