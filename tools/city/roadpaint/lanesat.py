# lanesat.py WAYS "piece:s,s,s;..." : middles of the car lanes at these stations, both directions, with the stretch each lane covers
import sys,collections,dumpin; W,L=sys.argv[1:3]; W=dumpin.ways(W); sys.argv=['x']; src=open('linecheck.py').read(); import streetnum as S,isl,numpy as np
c=S.city(); J=[(int(z.split(':')[0]),[float(q) for q in z.split(':')[1].split(',')]) for z in L.split(';')]; I={i for i,_ in J}; exec(src[src.index('def lat('):src.index('def lines(')]); D=dump(W)
for i,ss in J:
    for ab in(True,False):
        for q in sorted(D.get((i,ab),[]),key=lambda q:-q[len(q)//2,1]): print(i,'ab' if ab else 'ba','covers %.1f-%.1f of %.1f'%(q[0,0],q[-1,0],c.L[i]),' '.join('%g:%+.2f'%(s,np.interp(s,q[:,0],q[:,1])) for s in ss))
