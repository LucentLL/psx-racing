# uc/offlap.py DATA PROFILE TILELIST [OUTLINEDIR] : the coordinator's rule of 12-30 20:00: away from the lap today's game stays, piece by piece.
# Lists every old street piece on the lap's tiles that is not in the profile and whose lane record differs from today's, or whose curb rows reach more than 110 m from a crossing's end.
import sys,csv,json,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F; from olsplit import split
D,PF,TL=sys.argv[1:4]; k=F.Kit(D); rd=lambda p:[bytes(x) for x in F.PE.lane_records(open(p,'rb').read())[0]]; L='C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_'
lap={int(r['piece']) for r in csv.DictReader(open(PF),delimiter='\t')}; tl={tuple(map(int,l.split(','))) for l in open(TL) if l.strip()}; ok={}
for l in open('C:/Users/mcgee/PSXWork/batch1/from_medians/off_lap_lane_plan.tsv',encoding='utf-8'):
    c=l.rstrip('\n').split('\t')
    if c[0].isdigit() and c[10].startswith('KEEP'): ok[int(c[0])]=c[11] if len(c)>11 else 'KEEP'
ok.update({16570:'Rocky River Road West',16571:'Rocky River Road West',4041:'Tryon at the driveway'}); C={}; own={}
if len(sys.argv)>4:
    C=split(open(sys.argv[4]+'/charlotte_outlines.bytes','rb').read())[2]
    for j in json.load(open(sys.argv[4]+'/outlines145.json')):
        for r in j['rows']: own.setdefault(r['piece'],[]).append((j['junction'],r['s']))
bad=0
for q in('laneplan_read','laneplan'):
    a=rd(L+q+'.bytes'); b=k.lane[q][0]
    for e in range(len(a)):
        if a[e]==bytes(b[e]) or e in lap or e in ok: continue
        P=k.P[e]
        if not any((int(x//256),int(z//256)) in tl for x,z in P): continue
        bad+=1; print(q,e,k.names[k.E[e][2]],'(%.0f,%.0f)'%tuple(P[len(P)//2]),'record %d -> %d bytes'%(len(a[e]),len(b[e])))
for e,c in sorted(C.items()):
    if e in lap or e in ok or not any((int(x//256),int(z//256)) in tl for x,z in k.P[e]): continue
    s=[x[0] for x in c if max(x[3:])>.01]; o=[x for _,x in own.get(e,[])]
    far=max((min((abs(v-x) for x in o),default=999) for v in s),default=0)
    if far>110: bad+=1; print('curb rows',e,k.names[k.E[e][2]],'%.0f to %.0f m'%(min(s),max(s)),'crossings at',o)
print(bad,'finds off the lap')
