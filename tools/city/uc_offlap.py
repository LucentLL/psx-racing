# uc/offlap.py DATAFOLDER|LANEPLAN_READ.bytes PROFILE TILELIST [OUTLINEDIR] : the coordinator's rule of 12-30 20:00: away from the lap today's game stays, piece by piece.
# Lists every old street piece on the lap's tiles that is not in the profile and whose lane record differs from today's, or whose curb rows reach more than 110 m from a crossing's end.
import sys,csv,json,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F; from olsplit import split
D,PF,TL=sys.argv[1:4]; FILE=D if D.endswith('.bytes') else None; k=F.Kit('D:/Claude Code/scratch_1224/ground/t145/data95' if FILE else D); rd=lambda p:[bytes(x) for x in F.PE.lane_records(open(p,'rb').read())[0]]; L='C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_'
lap={int(r['piece']) for r in csv.DictReader(open(PF),delimiter='\t')}; tl={tuple(map(int,l.split(','))) for l in open(TL) if l.strip()}
ok={int(l.split('\t')[0]) for l in open('C:/Users/mcgee/PSXWork/batch1/off_lap_allowed.tsv',encoding='utf-8') if l[:1].isdigit()}
R=np.load('uc/lap_c7.npy')[:,:2]; onlap=lambda e:max(np.hypot(*(R-p).T).min() for p in np.asarray(k.P[e],float)[:,:2])<20   # the short links under the race road itself
C={}; own={}
if len(sys.argv)>4:
    C=split(open(sys.argv[4]+'/charlotte_outlines.bytes','rb').read())[2]
    for j in json.load(open(sys.argv[4]+'/outlines145.json')):
        for r in j['rows']: own.setdefault(r['piece'],[]).append((j['junction'],r['s']))
bad=0
for q in(('laneplan_read',) if FILE else ('laneplan_read','laneplan')):
    a=rd(L+q+'.bytes'); b=rd(FILE) if FILE else k.lane[q][0]
    for e in range(len(a)):
        if a[e]==bytes(b[e]) or e in lap or e in ok or onlap(e): continue
        P=k.P[e]
        if not any((int(x//256),int(z//256)) in tl for x,z in P): continue
        bad+=1; print(q,e,k.names[k.E[e][2]],'(%.0f,%.0f)'%tuple(P[len(P)//2]),'record %d -> %d bytes'%(len(a[e]),len(b[e])))
for e,c in sorted(C.items()):
    if e in lap or e in ok or onlap(e) or not any((int(x//256),int(z//256)) in tl for x,z in k.P[e]): continue
    s=[x[0] for x in c if max(x[3:])>.01]; o=[x for _,x in own.get(e,[])]
    far=max((min((abs(v-x) for x in o),default=999) for v in s),default=0)
    if far>110: bad+=1; print('curb rows',e,k.names[k.E[e][2]],'%.0f to %.0f m'%(min(s),max(s)),'crossings at',o)
print(bad,'finds off the lap')
