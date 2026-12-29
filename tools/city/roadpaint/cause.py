# cause.py : the wrong meters of the new pieces (lanelen.tsv) by cause
import sys,csv,collections; sys.argv=['x','tmp/x.bytes','tmp/x.tsv']; exec(open('set11.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes
K=Lanes('C:/Users/mcgee/PSXWork/medians145/kit46/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes'); E3=Lanes('tmp/lpten_k3e.bytes'); n=collections.Counter(); ex=collections.defaultdict(list)
for q in csv.DictReader(open('tmp/lanelen.tsv',encoding='utf-8'),delimiter='\t'):
    if q['state']!='new': continue
    i=int(q['piece']); s0,s1=int(q['s0']),int(q['s1']); few,many=float(q['lane_m_missing']),float(q['lane_m_too_many']); Lg=float(q['length']); k,d=make(i)
    P_=lambda r: PR[r[1] if r[1]!=255 else r[0]][2]
    ne,nk=P_(E3.r[i]),P_(K.r[i])
    if k!='ok': s='set not from the present reading'
    elif nk!=ne or (E3.r[i][1]!=K.r[i][1]): s='changed after the file was handed over (fit or curb)'
    elif d['N']!=ne: s='reading changed since the set was made'
    elif few:
        lo=[z for z in d['lost'] if min(z[2],s1)-max(z[1],s0)>3]
        s='second turn lane in the middle of the piece, no room in the plan' if lo else 'opens late at the start' if s0<20 else 'closes early at the end' if s1>Lg-20 else 'opens late inside'
    else: s='lane goes on too long / opens too early'
    n[s]+=few+many; ex[s].append((round(few),round(many),q['street'],i,s0,s1,q['read'],q['cars_from_to'],d['lost'] if k=='ok' else ''))
T_=sum(n.values())
for s,v in n.most_common(): print('%5.0f lane-m %4.1f %% %3d stretches  %s'%(v,100*v/T_,len(ex[s]),s)); [print('       ',*q) for q in ex[s][:7]]
