# gatefollow.py <in.json> <out.json> : a steep side road does not sag where the laid mouth ends. The drawn road runs on the "road height" field for its first 32 ft and only then on its own heights; past the mouth that field lies flat. FAULT 12-29 (NC 226A 7,627 m): 18 % up to the end, then 1 ft of sag 13 ft long. Cure: under a side road that fails the step check the field follows the road's own height.
import sys,json; F,O=sys.argv[1:3]; sys.argv=['x',F]
src=open('overroad.py',encoding='utf-8').read(); exec(src[src.index('import sys,json'):src.index('T=[tri(p)')])
g=np.column_stack([d['gx'],d['gz']])*2.; ry_=np.array(d['ry'],float); n=0; who=[]
for R in RO:
    r,L,c,y,_,b=R; q=np.arange(0,min(45.,c[-1]),.5); P=np.array([L.interpolate(k).coords[0] for k in q]); h=drawn(R,P,q,np.interp(q,c,y)); s=np.diff(h)/.5; j=np.abs(s[2:]-s[:-2]) if len(s)>4 else np.zeros(1)
    if j.max()<=.16: continue
    near=np.nonzero(np.hypot(*(g-np.array(r['xz'][:2])).T)<22)[0]; X=shapely.points(g[near]); e=shapely.distance(L,X); t=shapely.line_locate_point(L,X); p0=np.array(r['xz'][:2]); p1=np.array(r['xz'][2:4]); u=(p1-p0)/np.hypot(*(p1-p0)); al=(g[near]-p0)@u
    m=(e<r['w']/2+2.3)&(al>.2)&(t<16); ry_[near[m]]=np.interp(t[m],c,y)-.132; n+=int(m.sum()); who.append((round(r['st']),round(float(j.max()),2)))
d['ry']=[round(float(x),3) for x in ry_]; json.dump(d,open(O,'w'),separators=(',',':'),allow_nan=False); print('gates followed: %d field places at %d side roads'%(n,len(who)),who)
