# nbr.py ZONE FRAME LO HI [TRACEDIR] : another place's traced points that lie in a stretch u LO..HI of my frame (so paint and car lanes run on across the joint)
import sys,os; A=sys.argv[1:]; os.environ['PAINT_ZONES']='C:/Users/mcgee/PSXWork/lanes145/paint/b1'; sys.argv=['x']
import paintzones as P,numpy as np,re
O,d,n=P.frame(A[1]); lo,hi=float(A[2]),float(A[3])
D=A[4] if len(A)>4 else 'C:/Users/mcgee/PSXWork/lanes145/paint/b1'
def show(fr,l):
    p=[tuple(map(float,q.split(','))) for q in l.split('#')[0].split() if re.fullmatch(r'-?[\d.]+,-?[\d.]+',q)]
    if not p: return
    o,a,b=P.frame(fr); X=[o+a*u+b*v for u,v in p]; U=[(float((x-O)@d),float((x-O)@n)) for x in X]
    if any(lo<=u<=hi and abs(v)<14 for u,v in U): print(l.split()[0] if fr not in l[:4] else ' '.join(l.split()[:2]),' '.join('%.1f,%.2f'%q for q in U if lo-30<q[0]<hi+30),' '.join(w for w in l.split('#')[0].split()[1:] if '=' in w))
fr=None
for l in open(D+'/%s.txt'%A[0]):
    if l.startswith('frame'): fr=l.split()[1]
    elif l.strip() and l[0]!='#': show(fr or A[0],l)
import json; Z=json.load(open(D+'/zones.json') if os.path.exists(D+'/zones.json') else open('C:/Users/mcgee/PSXWork/lanes145/paint/b1/zones.json'))
for l in open(D+'/tracks.txt'):
    if l.strip() and Z.get(l.split()[0],{}).get('file')==A[0]: show(l.split()[0],l)
