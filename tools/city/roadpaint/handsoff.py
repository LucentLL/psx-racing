# handsoff.py CITY PLAN BASEPLAN OUT : street pieces whose left, right and S were set from traces or by hand: the chains of all tens, every piece whose road runs through a traced area, and every record of mine that differs from the plan before batch 1
import sys,os,glob,json; CT,PL,BP,OUT=sys.argv[1:5]; sys.path.insert(0,'.'); sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1')
from street import *
c=City(CT); a=Lanes(PL); b=Lanes(BP); W={}
for f in glob.glob('C:/Users/mcgee/PSXWork/batch1/from_medians/chains_ten*.txt'):
    for l in open(f):
        for w in l.split()[2:]:
            if w.isdigit(): W.setdefault(int(w),'chain')
Z=json.load(open(os.environ['PAINT_ZONES']+'/zones.json')); C=[z['at'] for z in Z.values() if 'at' in z]
for i,p in enumerate(c.P):
    if i in W or len(p)<2: continue
    if any(np.hypot(*(p-np.array(q)).T).min()<30 for q in C if abs(p[0][0]-q[0])<1200): W[i]='place'
for i in range(min(len(a.r),len(b.r))):
    if i not in W and a.r[i]!=b.r[i]: W[i]='set by hand'
open(OUT,'w').write('# piece\twhy (LANES: left, right, S and lane set of these pieces stay as they are)\n'+''.join('%d\t%s\n'%(i,W[i]) for i in sorted(W))); import collections; print(len(W),collections.Counter(W.values()))
R,_=rules(a); m=sorted({r[0] for r in R if r[3]==16}-set(W)); open(OUT,'a').write('# mark 16: stations every 5 m, both curbs from the survey, S read by hand from photos: inner side and S may move to the read island, write 5 m stations\n'+''.join('%d\tmark16\n'%i for i in m)); print('mark 16 besides',len(m))
