# phneed.py FIRST LAST [write] : photo frames (NC OneMap, 292.6 m, 15 cm a pixel) that the readers' folders FIRST to LAST still lack; first the share of red per folder. "write" puts them behind the request list of N/photos (fetch.py there gets them, NEW.tsv names them: mos.py reads it)
import sys,csv,collections; F0,F1=int(sys.argv[1]),int(sys.argv[2]); WR=len(sys.argv)>3; sys.argv=['x']; import mos,street as St,streetnum as S,numpy as np
from photo_to_city import city_to_photo
c=S.city(); import os; IX=np.array([(x,z,m) for f,x,z,m,p in mos.J.IX if p/m>5 and os.path.exists(f)],float); HALF=146.304; Q=[]; lab=[]
for r in csv.DictReader(open('tmp/pile2_list.tsv',encoding='utf-8'),delimiter='\t'):
    f=int(r['folder'])
    if not F0<=f<=F1: continue
    i=int(r['piece']); a,b=float(r['from']),float(r['to']); P=np.array(c.P[i],float)[:,:2]; s=np.arange(a,b+.1,10.); X=St.at(P,s)
    for p in X: q=city_to_photo(*p); Q.append(q); lab.append((r['reader'],f))
Q=np.array(Q,float); cov=np.zeros(len(Q),bool); R=14.
for k in range(0,len(Q),500):
    q=Q[k:k+500]; cov[k:k+500]=((np.abs(q[:,None,0]-IX[None,:,0])+R<=IX[None,:,2]/2)&(np.abs(q[:,None,1]-IX[None,:,1])+R<=IX[None,:,2]/2)).any(1)
D=collections.defaultdict(list); [D[l].append(not v) for l,v in zip(lab,cov)]; print(' '.join('%s%d %.0f%%'%(l[0],l[1],100*np.mean(v)) for l,v in sorted(D.items(),key=lambda t:(t[0][1],t[0][0]))))
U=np.unique(np.round(Q[~cov],1),axis=0); need=[]; L=HALF-R
while len(U):   # greedy: the frame that takes most of the places round the most western one left
    p=U[np.argmin(U[:,0]+.001*U[:,1])]; near=U[(U[:,0]<=p[0]+2*L)&(np.abs(U[:,1]-p[1])<=2*L)]; best=None
    for z0 in np.unique(np.round(near[:,1],0)):
        for lo in (z0,z0-2*L):
            if not lo-1e-6<=p[1]<=lo+2*L+1e-6: continue
            n=((near[:,1]>=lo-.01)&(near[:,1]<=lo+2*L+.01)).sum()
            if best is None or n>best[0]: best=(n,lo)
    cx,cz=p[0]+L-.01,best[1]+L; need.append((cx,cz)); U=U[~((np.abs(U[:,0]-cx)<=L+.02)&(np.abs(U[:,1]-cz)<=L+.02))]
print(len(need),'frames for',int((~cov).sum())*10,'m')
if WR:
    # game metres -> degrees, from the frames on file (request list of the signals)
    A=[];B=[]
    pos={}
    for l in open('D:/Claude Code/scratch_1221/aerial_signals/INDEX.tsv',encoding='utf-8'):
        q=l.split('\t'); 
        try: pos[q[0].split('/')[-1][:-4]]=(float(q[1]),float(q[2]),float(q[3]))
        except: pass
    for l in open('D:/Claude Code/scratch_1221/aerial_signals/REQUESTS.txt',encoding='utf-8'):
        q=l.rstrip('\n').split('\t')
        if q[0] in pos and abs(pos[q[0]][2]-292.6)<.2: b=[float(v) for v in q[1].split(',')]; x,z,_=pos[q[0]]; A.append((x,z,1)); B.append(b)
    A=np.array(A); B=np.array(B); K,res,_,_=np.linalg.lstsq(A,B,rcond=None); e=np.abs(A@K-B).max(0)*[91000,111000,91000,111000]; print('fitted on',len(A),'frames, largest error in metres',e.round(2)); assert e.max()<1.5
    N='C:/Users/mcgee/PSXWork/lanes145/photos/'; old=sum(1 for l in open(N+'REQUESTS.txt'))
    with open(N+'REQUESTS.txt','a',newline='\n') as f, open(N+'NEW.tsv','a',newline='\n') as g:
        t=open(N+'NEW.tsv').read(); g.write('' if t.endswith('\n') else '\n')
        for k,(x,z) in enumerate(need): nm='pl%d_%04d'%(F0,k); b=np.array([x,z,1])@K; f.write('%s\t%.8f,%.8f,%.8f,%.8f\t1920,1920\n'%(nm,*b)); g.write('%s.jpg\t%.1f\t%.1f\t292.6\t1920\n'%(nm,x,z))
    print('written behind',old,'older requests')
