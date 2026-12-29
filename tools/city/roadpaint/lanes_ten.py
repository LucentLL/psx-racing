# lanes_ten.py OUT.tsv STREET|STREET.. : for every stretch of GROUND's cc_streets.tsv (outer curb over 6 ft off the survey) on these streets: what the photo says about its lanes (PHOTOLANES' merged_sections.tsv, my own traced places) against the lanes the plan lays there. The count never comes from the width.
import csv,collections,re,sys; OUT,ST=sys.argv[1:3]; sys.argv=['x']; sys.path.insert(0,'.')
from street import *
import os; PL=os.environ.get('LPR','lp40_k.bytes'); RT='D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/'; T=ST.split('|'); c=City(RT+'charlotte_city.bytes'); l=Lanes(PL); PR=LC.PROFILES
hands=set(int(x) for x in re.findall(r'^\s*(\d+)',open('C:/Users/mcgee/PSXWork/batch1/from_lanes/hands_off.txt').read(),re.M))
sec=collections.defaultdict(list)
for r in csv.reader(open('D:/Claude Code/scratch_1221/photolanes/merged_sections.tsv',encoding='utf-8'),delimiter='\t'):
    if r and r[0].isdigit(): sec[int(r[0])].append((float(r[1]),float(r[2]),r[3],r[4],r[5]))
def cnt(x):   # section -> (straight b->a, turn b->a, straight a->b, turn a->b, centre, bike/parking)
    b=f=tb=tf=0; m='-'; w=0
    for t in x.split():
        if t[0]=='<': turn=t[1:] in('l','r'); tb+=turn; b+=not turn
        elif t[0]=='>': turn=t[1:] in('l','r'); tf+=turn; f+=not turn
        elif t[0] in 'YCPM': m=t
        elif t[0] in 'bpeh': w+=1
    return b,tb,f,tf,m,w
def game(i):
    r=l.r[i]; e=c.E[i]
    if r and r[2]&8: n=list(r[3:8]); return 'set %d+%d c%d'%(n[0],n[1],n[2]&15),n[0]+n[1]+(n[2]&15>=2)
    p=e['prof']
    if r: p=r[1] if r[1]!=255 else r[0]
    return PR[p][0],PR[p][2]
G=collections.defaultdict(list)
for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/cc_streets.tsv'),delimiter='\t'):
    if r['kind']=='out' and any(t in r['name'] for t in T): G[int(r['piece'])].append((r['side'],float(r['s0']),float(r['s1']),float(r['off_ft']),r['name']))
o=['piece\tname\tside\ts0\ts1\toff_ft\tlanes_now\tphoto\tstate\tnote']; tot=collections.Counter(); km=collections.Counter()
for i in sorted(G,key=lambda i:(G[i][0][4],i)):
    for sd,a,b,off,nm in G[i]:
        g,n=game(i); S=[(max(a,x),min(b,y),s,q,t) for x,y,s,q,t in sec.get(i,[]) if min(b,y)-max(a,x)>2]; good=[s for s in S if s[3] in 'SL' and s[2] not in('J','?','0') and '?' not in s[2]]; cov=sum(s[1]-s[0] for s in good)/(b-a)
        if i in hands: st='hands off (traced place)'
        elif cov<.6: st='read needed'
        else:
            same=0
            for x,y,s,q,t in good:
                B,tb,F,tf,m,w=cnt(s); tn=B+tb+F+tf+(m[0]=='C'); same+=(y-x)*(tn==n)
            st='read, same count' if same>.85*sum(s[1]-s[0] for s in good) else 'read, other count'
        L=cum(c.P[i])[-1]; km[(st,'wide' if off>0 else 'narrow')]+=b-a
        o.append('%d\t%s\t%s\t%.0f\t%.0f\t%+.1f\t%s\t%s\t%s\t'%(i,nm,sd,a,b,off,g,' | '.join('%.0f-%.0f %s %s'%(s[0],s[1],s[2],s[3]) for s in S) or '-',st))
open(OUT,'w',encoding='utf-8',newline='\n').write('\n'.join(o)+'\n')
for k,v in sorted(km.items()): print('%-28s %-7s %.1f km'%(*k,v/1000))
