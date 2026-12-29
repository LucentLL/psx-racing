import sys; F,ST=sys.argv[1],float(sys.argv[2]); sys.argv=['x',F]
src=open('overroad.py').read(); i=src.index("for R in RO:      # no step"); exec(src[src.index('import sys,json'):i])
for R in RO:
    r,L,c,y,_,b=R
    if abs(r['st']-ST)>1.5: continue
    q=np.arange(0,8,.5); P=np.array([L.interpolate(k).coords[0] for k in q]); h=drawn(R,P,q,np.interp(q,c,y)); print(np.round(h,2)); print(np.round(np.interp(q,c,y),2)); print({k:v for k,v in r.items() if k not in('xz','y')})
