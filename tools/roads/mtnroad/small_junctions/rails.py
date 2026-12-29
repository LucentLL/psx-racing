# rails.py <stage> <list.txt> <file.json> ... : the guardrails read off the photo strips, into laid pieces (or a joined file). A line of the list: s:v s:v ... (lap metres on the photo : metres right of the lap); only points inside a laid stretch (8 m over its ends) are taken.
# A laid stretch has no rail of the stage any more (WideMouths), so one that is not read here is simply gone: found 12-29 on ten pieces at once.
import sys,json,os,numpy as np; os.environ['MTN_ST']=sys.argv[1]; os.environ.setdefault('MTN_YR','0,99999'); sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); from stages import *; import shapely; from shapely.geometry import LineString
st=Stage(sys.argv[1]); R=[[tuple(map(float,q.split(':'))) for q in l.split('#')[0].split()] for l in open(sys.argv[2]) if l.split('#')[0].strip()]
for f in sys.argv[3:]:
    J=json.load(open(f)); r=J.get('rest') or []; laid=[]; a=J['from']
    for i in range(0,len(r),2): laid.append((a,r[i])); a=r[i+1]
    laid.append((a,J['to'])); sx=lambda m: float(st.s[min(max(int(m/4),0),len(st.s)-1)]); laid=[(sx(a),sx(b)) for a,b in laid]
    H=shapely.STRtree([shapely.Polygon(np.array(p['v'],float).reshape(-1,3)[q][:,[0,2]]) for p in J['parts'] if p['m'] in('asphalt','gravel','concrete') for q in np.array(p['t']).reshape(-1,3)]); G=H.geometries; n=0; m=0.; J['fences']=[q for q in J.get('fences') or [] if not q.get('read')]
    for K in R:
        K=np.array(K); d=np.r_[0,np.cumsum(np.hypot(*np.diff(K,axis=0).T))]; u=np.arange(0,d[-1]+.4,.5); s,v=np.interp(u,d,K[:,0]),np.interp(u,d,K[:,1]); ok=np.zeros(len(s),bool)
        for a,b in laid: ok|=(s>=a-(0 if a<=0 else 0.))&(s<=b)
        # a rail read a hand's breadth inside the laid edge stands a foot outside it (three feet at the most)
        sg=np.sign(v.mean()); w=v.copy()
        for turn in range(9):
            P=st.at(s)+st.right(s)*w[:,None]; near=np.array([any(G[i].distance(shapely.Point(p_))<.3 for i in H.query(shapely.Point(p_).buffer(.31))) for p_ in P])&ok
            if not near.any(): break
            w=np.where(near,w+sg*.1,w)
        from scipy.ndimage import gaussian_filter1d; w=sg*np.maximum(sg*w,sg*gaussian_filter1d(w,2,mode='nearest')); v=w; P=st.at(s)+st.right(s)*v[:,None]
        ok&=~np.array([any(G[i].distance(shapely.Point(p_))<.16 for i in H.query(shapely.Point(p_).buffer(.17))) for p_ in P])      # what still reaches into a drive's mouth is left off
        for j in np.split(np.arange(len(s)),np.nonzero(np.diff(ok.astype(int)))[0]+1):
            if not ok[j[0]] or len(j)<8: continue
            L=LineString(P[j]); hit=[G[i] for i in H.query(L.buffer(.12)) if G[i].intersects(L.buffer(.12))]; bad=shapely.union_all(hit).intersection(L.buffer(.12)).area/.24 if hit else 0.
            if bad>.3: print('FAIL rail over the pavement or a drive, %.1f m, at %.0f m (%.1f)'%(bad,s[j].mean(),v[j].mean()))
            J['fences'].append({'kind':'rail','p':[round(float(x),2) for x in P[j].ravel()],'read':1}); n+=1; m+=L.length
    json.dump(J,open(f,'w'),separators=(',',':'),allow_nan=False); print(f,'%d rails, %.0f m'%(n,m))
