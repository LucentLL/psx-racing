# one3e.py : pieces of the trial (ten3e) whose new lane set has a stretch only LANES counted, and the share of the new sets by reader
import sys,json,csv,collections
sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes
A,B=Lanes('lp40_k.bytes'),Lanes('tmp/lpten_k3e.bytes'); D=[i for i in range(len(B.r)) if A.r[i]!=B.r[i]] if isinstance(B.r,list) else [i for i in B.r if A.r.get(i)!=B.r[i]]
km=collections.Counter(); o=[]; miss=[]
for i in D:
    if i not in T: miss.append(i); continue
    r=T[i]; now=int(r[3] or 0); two=not c.E[i]['oneway']; bad=[]
    for a,b,x,g,n,f in merge(i):
        if x=='J' or b-a<12: continue
        w=sum(z.startswith('>') for z in x.split()); ag=sum(z.startswith('<') for z in x.split()); tot=w+ag+(1 if 'C' in x.split() else 0)
        ov=[z for z in BL[i] if min(z[1],b)-max(z[0],a)>.5*min(b-a,z[1]-z[0]) and z[4]]; ok=any(z[2]==w and (not two or z[3] is None or z[3]==ag) for z in ov)
        m=[z for z in M[i] if min(z[1],b)-max(z[0],a)>.6*(b-a)]; k=m[0][2] if m else 'nobody'
        s='machine' if k=='fits, number fixed' else 'fresh reader' if ok else 'machine counts otherwise' if k in('too few','too many') and b-a>=14 else 'one reader'
        nw='new number' if tot!=now else 'number as today'; km[(nw,s)]+=b-a
        if s in('one reader','machine counts otherwise') and tot!=now: bad.append((round(a),round(b),x,s))
    if bad: o.append((i,r[1],round(sum(q[1]-q[0] for q in bad)),'; '.join('%d-%d %s (%s)'%q for q in bad)))
if __name__=='__main__':
    F='C:/Users/mcgee/PSXWork/batch1/from_lanes/one_reader_ten3e.tsv'; o.sort(key=lambda q:(q[1],-q[2]))
    with open(F,'w',encoding='utf-8',newline='\n') as h:
        h.write('# pieces of the trial (charlotte_laneplan_ten3e.bytes) with a NEW lane number on a stretch only LANES has counted, or where the machine counts otherwise. Fine for the trial, named on the sheet; into no city bake before a second reader (folders lanecount5 to 9)\npiece\tstreet\tmeters\tstretches (from-to, my count, state)\n')
        h.writelines('\t'.join(map(str,q))+'\n' for q in o)
    print('changed records',len(D),'not in set table',len(miss),miss[:20]); print('pieces in list',len(o),'m',sum(q[2] for q in o)); t=sum(km.values()); print({k:(round(v/1000,1),'%d %%'%(100*v/t)) for k,v in km.most_common()})
    z=collections.Counter(q[1] for q in o); print(z.most_common())
