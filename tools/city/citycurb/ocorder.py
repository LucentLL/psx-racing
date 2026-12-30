# ocorder.py TAG LANEPLAN OUT.tsv : the stretches of 60 ft and more whose outer curb is over 6 ft off the survey, in the order of work: beside a race, then streets of four lanes and more, then the rest, each by length.
import sys,os,json,glob,collections,numpy as np; 
import cmap as S,planread; from shapely.geometry import LineString,Point; from citytwin import twinside
tag,plan,out=sys.argv[1:4]; PL,_=planread.read(plan); E=S.E; TEN=set(filter(None,os.environ.get('TRIAL','').split('|')))
R=[]
for f in glob.glob(os.path.join(S.REPO,'Assets','PSXRacing','Resources','CityTracks','*.json')):
    try: P=np.array(json.load(open(f))['route']['pts'],float).reshape(-1,2)
    except Exception: continue
    if len(P)>1: R.append((os.path.basename(f)[:-5],LineString(P)))
D=np.load('cc/oc_%s.npy'%tag); ST=open('cc/oc_%s.txt'%tag).read().split('\n'); G=collections.defaultdict(list)
for r,s in zip(D,ST): G[int(r[0]),int(r[1])].append((r[2],r[3],s,r[4],r[5],r[6]))
O=[]
for (i,k),l in G.items():
    l.sort(key=lambda x:x[0]); run=[]
    for x in l+[None]:
        off=None if x is None or np.isnan(x[1]) or x[2] not in('take','read') else x[3]-x[1]; hit=off is not None and abs(off)>1.83
        if run and (not hit or x[0]-run[-1][0]>9 or (off>0)!=(run[-1][3]-run[-1][1]>0)):
            L=run[-1][0]-run[0][0]+4
            if L>=18:
                e=E[i]; m=run[len(run)//2]; st=PL[i][3]; lanes=(st[0]+st[1]+(1 if (st[2]&15)>=2 else 0)) if st else e['lanes']; tw=twinside(S,e); four=lanes*(2 if tw else 1)>=4; p=Point(m[4],m[5]); rc=' '.join(sorted(n for n,g in R if g.distance(p)<22))
                O.append((0 if rc else 1 if four else 2,-L,i,e['name'],e['cls'],'LR'[k],run[0][0],run[-1][0],np.median([(q[3]-q[1])/.3048 for q in run]),lanes,'half' if tw else 'whole','yes' if st else 'no',collections.Counter(q[2] for q in run).most_common(1)[0][0],m[4],m[5],rc,'yes' if e['name'] in TEN else ''))
            run=[]
        if hit: run.append(x)
O.sort(); W=open(out,'w',encoding='utf-8'); W.write('order\tgroup\tm\tpiece\tname\tcls\tside\ts0\ts1\toff_ft\tlanes_now\tstreet\tlanes_read\tstatus\tx\tz\traces\ttrial\n')
for n,o in enumerate(O): W.write('%d\t%s\t%.0f\t%d\t%s\t%d\t%s\t%.0f\t%.0f\t%+.1f\t%s\t%s\t%s\t%s\t%.0f\t%.0f\t%s\t%s\n'%(n+1,('race','4 lanes+','rest')[o[0]],-o[1],*o[2:]))
W.close(); mi=lambda q:-sum(o[1] for o in q)/1609.344
for g,nm in enumerate(('beside a race','four lanes and more','the rest')): q=[o for o in O if o[0]==g]; print('%-20s %5d stretches %6.1f miles | take %.1f, read first %.1f'%(nm,len(q),mi(q),mi([o for o in q if o[12]=='take']),mi([o for o in q if o[12]=='read'])))
q=[o for o in O if o[16]]; print('ten trial streets    %5d stretches %6.1f miles | take %.1f, read first %.1f'%(len(q),mi(q),mi([o for o in q if o[12]=='take']),mi([o for o in q if o[12]=='read'])))
