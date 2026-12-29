# racenear.py DUMPDIR x,z R : races whose rivals' road passes within R m of a point, with the direction in which they pass
import sys,glob,os,csv,numpy as np
D,p,R=sys.argv[1:4]; p=np.array(list(map(float,p.split(',')))); R=float(R)
for f in sorted(glob.glob(D+'/*')):
    r=list(csv.reader(l for l in open(f,errors='ignore') if l[0]!='#')); ix,iz=0,2
    P=[]
    for q in r:
        try: P.append((float(q[ix]),float(q[iz])))
        except: pass
    P=np.array(P); d=np.hypot(*(P-p).T); i=int(d.argmin())
    if d[i]<R: a,b=max(0,i-12),min(len(P)-1,i+12); print('%.1f'%d[i],os.path.basename(f),'from',P[a].round(0),'to',P[b].round(0))
