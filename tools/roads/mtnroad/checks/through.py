import sys; sys.argv=[sys.argv[0],sys.argv[1],sys.argv[2],'waypoints.npy']
src=open('mtncheck.py').read(); exec(src[:src.index("rim=np.isin(kk,LAND)")])
own=np.concatenate([[k[0]+'/'+k[1]]*int(soup.up(G[k]).sum()) for k in OTH]); import re,collections
C=collections.defaultdict(lambda:[0,0.,set()])
for x in np.nonzero(h)[0]: q=C[(str(kk[x]),own[j[x]])]; q[0]+=ar[x]; q[1]=max(q[1],yg[x]-ys[x]); q[2].add(lap(pts[x][[0,2]]))
for k,(a,b,c) in sorted(C.items(),key=lambda q:-q[1][0])[:22]: print(k,'%.1f m2, up to %.1f in'%(a,b*39.4),sorted(c)[:6])
