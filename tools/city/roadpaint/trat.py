# trat.py TRACEDIR x,z R : trace lines that pass within R of a point, with their nearest end
import sys,os,glob; A=sys.argv[1:]; os.environ['PAINT_ZONES']=A[0]; sys.argv=['x']; sys.path.insert(0,'.')
import paintplan as pp,numpy as np
R=float(A[-1])
for f in sorted(glob.glob(A[0]+'/??.txt')):
    for it in pp.load(f):
        if it['kind'] not in pp.LINES: continue
        P=pp.smooth(it['xy'],.4 if 'lam' in it else 1.,it.get('lam'))
        for w in A[1:-1]:
            x=np.array(list(map(float,w.split(',')))); d=np.hypot(*(P-x).T)
            if d.min()<R: print(w,'|',os.path.basename(f),it['frame'],it['ln'],it['kind'],'ends',P[0].round(2),P[-1].round(2),'dist to ends %.2f %.2f'%(d[0],d[-1]),{k:v for k,v in it.items() if k in('hidden','fix','lam','hold')})
