# phreq.py LIST.tsv : asks for the fine photos (120 m squares, 6.2 cm a pixel, grid of 115 m) that are not on file for a list of places (100 m round each); writes them behind ph/REQUESTS.txt
import sys,csv,os,re; L=sys.argv[1]; sys.argv=['x']; import mos,numpy as np
PH='C:/Users/mcgee/PSXWork/lanes145/paint/ph/'; R={}
for l in open(PH+'REQUESTS.txt'):
    m=re.match(r'U_(-?\d+)_(-?\d+)\t(\S+)\t',l)
    if m: R[(int(m[1]),int(m[2]))]=list(map(float,m[3].split(',')))
IX=[(f,x,z,m,p) for f,x,z,m,p in mos.J.IX if os.path.exists(f)]; C={}
for f,x,z,m,p in IX:
    q=re.match(r'U_(-?\d+)_(-?\d+)\.jpg',os.path.basename(f))
    if q: C[(int(q[1]),int(q[2]))]=(x,z)
K=np.array(list(C)); X=np.array([C[tuple(k)] for k in K]); B=np.array([[(R[tuple(k)][0]+R[tuple(k)][2])/2,(R[tuple(k)][1]+R[tuple(k)][3])/2] for k in K]); H=np.array([[R[tuple(k)][2]-R[tuple(k)][0],R[tuple(k)][3]-R[tuple(k)][1]] for k in K]).mean(0)
A=np.c_[K,np.ones(len(K))]; fx=np.linalg.lstsq(A,X,rcond=None); fb=np.linalg.lstsq(A,B,rcond=None); print('grid fit, worst m',abs(A@fx[0]-X).max(),'worst deg',abs(A@fb[0]-B).max()); print(fx[0].round(2).tolist())
fine=[(x,z,m) for f,x,z,m,p in IX if m/p<.07]; need=set()
for l in list(csv.reader(open('C:/Users/mcgee/PSXWork/batch1/'+L),delimiter='\t'))[1:]:
    x,z=float(l[2]),float(l[3])
    for dx in range(-100,101,20):
        for dz in range(-100,101,20):
            p=np.array([x+dx,z+dz])
            if min(abs(dx),abs(dz))>50 or any(max(abs(a-p[0]),abs(b-p[1]))<m/2-1 for a,b,m in fine): continue
            k=np.round(np.linalg.solve(fx[0][:2].T,p-fx[0][2])).astype(int); need.add(tuple(k.tolist()))
need-=set(R); print(len(need),sorted(need))
with open(PH+'REQUESTS.txt','a') as f:
    for k in sorted(need): c=np.array([k[0],k[1],1])@fb[0]; a,b=c-H/2; e,g=c+H/2; f.write('U_%d_%d\t%.8f,%.8f,%.8f,%.8f\t1920,1920\n'%(k[0],k[1],a,b,e,g))
