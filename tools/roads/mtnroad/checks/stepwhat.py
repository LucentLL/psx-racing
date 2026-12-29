import sys,json,numpy as np,soup; from scipy.ndimage import gaussian_filter1d
d=json.load(open(sys.argv[1])); G=soup.read(sys.argv[2]); wp=np.load(sys.argv[3]); K=[k for k in G if k[0].startswith(('SideRoad_','GroundN','RoadEdge','Road')) and 'Paint' not in k[1]]; T=[];L=[]
for k in K: t=G[k][soup.up(G[k])]; T.append(t); L+=[k]*len(t)
S=soup.Top(np.concatenate(T)); i0=int(d['from']/4)
for a in sys.argv[4:]:
    m,o=map(float,a.split(':')); i=m/4; s=np.arange(i-3,i+3,.025); C=np.stack([np.interp(s,np.arange(len(wp)),wp[:,k]) for k in (0,2)],1); A=np.gradient(gaussian_filter1d(C,30,axis=0,mode='nearest'),axis=0); A/=np.linalg.norm(A,axis=1)[:,None]; N=np.stack([A[:,1],-A[:,0]],1); y,j=S.at(C+N*o); g=np.abs(y[2:]-2*y[1:-1]+y[:-2]); z=np.argsort(-g)[:3]; print(a,'room',round(float(d['wl'][int(i)-i0]),1),round(float(d['wr'][int(i)-i0]),1),[(round(4*float(s[q+1]),1),round(float(g[q])*39.4,1),L[j[q]][0][-14:]+'|'+L[j[q]][1][-12:],L[j[q+2]][0][-14:]+'|'+L[j[q+2]][1][-12:]) for q in z])
