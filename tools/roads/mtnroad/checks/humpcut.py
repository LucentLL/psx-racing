# humpcut.py <in.json> <out.json> : round heaps the survey made out of hedges and bushes, taken down to the ground around them (only heaps up to 45 ft across that stand on fairly level ground, away from the land's edge)
import sys; AR=sys.argv[:]; src=open('humps.py').read(); sys.argv=['humps.py',AR[1]]; import io,contextlib
G_=globals()
with contextlib.redirect_stdout(io.StringIO()): exec(src[:src.index('R=[r for r in R')],G_)
from scipy.ndimage import gaussian_filter,binary_dilation,map_coordinates
yy,xx=np.indices(Y.shape); CUT=np.zeros(Y.shape); 
for k in range(1,n+1):
    m=L==k; a=m.sum(); i=maximum_position(H,L,k)
    if a<4 or a>220: continue
    dist=np.hypot(yy-i[0],xx-i[1]); ring=ok&(dist>7)&(dist<11)&(H<.4); rel=np.percentile(Y[ring],90)-np.percentile(Y[ring],10) if ring.sum()>30 else 99; r=R[k-1]; go=rel<3. and H[i]/rel>.5
    print('%6d m %+4.0f m off: %.1f ft high, %d m2, ground around it within %.1f ft: %s'%(r[2],r[3],H[i]*3.28,a,rel*3.28,'taken down' if go else 'left (a slope or a bank)'))
    if go: b=binary_dilation(m,iterations=4); CUT=np.maximum(CUT,np.where(b,H,0))
CUT=np.where(CUT>.05,CUT,0); O2=gaussian_filter(np.where(ok,O,0),1.2)/np.maximum(gaussian_filter(ok*1.,1.2),1e-6); g=gaussian_filter((CUT>0)*1.,1.); tot=0
for p in d['parts']:
    if p['m'] not in('verge','floor'): continue
    V=np.array(p['v'],float).reshape(-1,3); q=[(V[:,0]-x0)/h,(V[:,2]-z0)/h]; w=map_coordinates(np.minimum(g*2,1),q,order=1); o=map_coordinates(O2,q,order=1); lo=(w>.02)&(V[:,1]>o+.05)
    if lo.any(): tot+=lo.sum(); V[lo,1]-=(w*(V[:,1]-o-.03))[lo]; p['v']=[round(float(x),4) for x in V.ravel()]
print('corners taken down:',tot); json.dump(d,open(AR[2],'w'),separators=(',',':'),allow_nan=False)
