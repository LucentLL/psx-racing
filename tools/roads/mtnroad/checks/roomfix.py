# roomfix.py <wide.json> <dump> <waypoints> <out.json> : the race's room (one value a waypoint) taken back where a line inside it runs onto a curb
import sys,json,numpy as np,soup; from scipy.ndimage import gaussian_filter1d
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); wp=np.load(sys.argv[3]); i0,i1=int(d['from']/4),int(d['to']/4); W=wp[i0:i1+1]; S=soup.Top(np.concatenate([G[k][soup.up(G[k])] for k in G if k[0].startswith('SideRoad_W') and 'Paint' not in k[1]]))
s=np.arange(0,(i1-i0)+.001,.05); C=np.stack([np.interp(s,np.arange(len(W)),W[:,k]) for k in (0,2)],1); A=np.gradient(gaussian_filter1d(C,15,axis=0,mode='nearest'),axis=0); A/=np.linalg.norm(A,axis=1)[:,None]; N=np.stack([A[:,1],-A[:,0]],1); n=0
for key,sg in (('wl',-1),('wr',1)):
    w=np.array(d[key],float); free=np.full(len(s),20.)
    base=S.at(C+N*sg*2.)[0]; prev=base.copy()
    for o in np.arange(2.1,14.6,.1):
        y=S.at(C+N*sg*o)[0]; st=(np.abs(y-prev)>.06)|(y<-1e8); free=np.where(st&(free>19),o-.1,free); prev=y
    for i in range(len(W)):
        q=np.abs(s-i)<1.; m=free[q].min()
        if m<w[i]-.25 and m>1.8 and 4*(i0+i)<d["to"]-6: w[i]=m; n+=1; print("  ",sys.argv[1][-12:],key,4*(i0+i),"room",d[key][i],"->",round(m,2))
    d[key]=[round(float(x),2) for x in w]
json.dump(d,open(sys.argv[4],'w'),separators=(',',':')); print('waypoints with less room now:',n,'least',min(min(d['wl']),min(d['wr'])))
