import sys; A,B,CT=sys.argv[1:4]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
a=Lanes(A);b=Lanes(B);c=City(CT); print(len(a.r),len(b.r)); D=[i for i in range(len(a.r)) if a.r[i]!=b.r[i]]; print(len(D))
S=[i for i in D if a.r[i][:1+0]!=b.r[i][:1] or a.r[i][:a.hdr(i)][:8]!=b.r[i][:b.hdr(i)][:8]]; print('sets differ',S)
print('S shift differs',[i for i in D if (lambda x,y: x.shape!=y.shape and abs(np.interp(np.arange(0,cum(c.P[i])[-1],5.),x[:,0],x[:,3])-np.interp(np.arange(0,cum(c.P[i])[-1],5.),y[:,0],y[:,3])).max()>.02 or x.shape==y.shape and np.nanmax(abs(np.nan_to_num(x[:,3])-np.nan_to_num(y[:,3])))>.02)(a.get(i,cum(c.P[i])[-1]),b.get(i,cum(c.P[i])[-1]))])
ra,_=rules(a); rb,_=rules(b); print('rules only in a',[r for r in ra if r not in rb][:20],'only in b',[r for r in rb if r not in ra][:20]); print(D)
