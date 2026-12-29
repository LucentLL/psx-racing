# outl.py KIT PLACE u v half k : photo square with the outlines (red curb), island curbs (magenta) and the car lanes (cyan) of a package
import sys,os; K,p,u,v,h,k=sys.argv[1],sys.argv[2],*map(float,sys.argv[3:7]); os.environ['PAINT_ZONES']=K+'/traces'; sys.argv=['x']; sys.path.insert(0,'.')
import strips as S,numpy as np,paintzones as Z,paintplan as pp
sys.path.append('D:/Claude Code/wt/lanes1224/tools/city/roadpaint'); import plan_curbs as C
im,D,px,_=S.row(p,'u',u-h,u+h,v,h,k); O,d,n=Z.frame(p); f=lambda q:tuple(px(float((np.array(q)-O)@d),float((np.array(q)-O)@n)))
def near(q): return abs((np.array(q)-O)@d-u)<h and abs((np.array(q)-O)@n-v)<h
for L,c in((C.islands(K+'/CityPlan/charlotte_islandplan.bytes'),(255,0,255)),(C.outlines(K+'/CityPlan/charlotte_outlines.bytes'),(255,30,30))):
    for a,b in L:
        if near(a) or near(b): D.line([f(a),f(b)],fill=c,width=3)
for l in open(K+'/traces/tracks.txt'):
    if l[0]=='#' or ':' not in l: continue
    t,q=l.split(':',1); o,e,m=Z.frame(t.split()[0]); q=np.array([list(map(float,w.split(','))) for w in q.split()]); X=pp.smooth(o+q[:,:1]*e+q[:,1:]*m,1.,None); I=[x for x in X if near(x)]
    if len(I)>1: D.line([f(x) for x in I],fill=(0,255,255),width=2); D.text(f(I[len(I)//2]),t.strip(),fill=(255,255,0))
import isl
WK=os.environ.get('WK')
if WK:
    for t,k,ln,P in isl.ways('C:/Users/mcgee/PSXWork/lanes145/sim/%s/ways.txt'%WK):
        if str((t,k)).replace(' ','').replace("'",'') not in os.environ['WS'].split(';'): continue
        for x,y in zip(P,P[1:]):
            if near(x) and near(y): D.line([f(x),f(y)],fill=(80,255,80),width=3)
im.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+(os.environ.get('OUT') or 'outl')+'.jpg',quality=90); print(im.size)
