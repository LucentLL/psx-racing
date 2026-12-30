# lapgen.py : a lap's streets as profiles, from a table. A lap module (lap485.py ...) gives ROADS = {name: [pieces]}, PAIR, and calls build(): every roadway is made as in lap7.py (lines and counts read on the photo, shoulder and curbs of the survey, tapers, joins to today's streets at both ends).
#   exits(): a ramp or turn roadway that leaves as a lane of the road takes that lane at its node; one that joins as a lane brings it (found by itself, nothing is named by hand).
import sys; sys.path[:0]=['.']; sys.argv=sys.argv if __name__=='__main__' else ['x']
import streetnum as S,roadline as RL,profile as PF,csv,os,numpy as np
TODAY='D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/'; TW='tmp/today_L.txt'
READS=['rd10/ext9.txt','rd10/ext8.txt','rd10/race7.txt','rd10/pile_a.txt','rd10/pile_b.txt','rd10/pile2_a.txt','rd10/pile2_b.txt','rd10/ext7.txt']; LINES=['tmp/race_lines.tsv','tmp/lap_opp_lines.tsv','tmp/ext_lines.tsv','tmp/ext_lines2.tsv']
class Lap: pass
def base(lines=()):
    z=Lap(); z.c=S.city(); z.CH,z.P=RL.chains(z.c); z.rd=PF.Read(z.c,[f for f in READS if os.path.exists(f)]); z.LN=PF.table(LINES+list(lines)); PF.Road.sig=PF.signals(TODAY+'charlotte_city.bytes')
    z.MPH={}
    for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t'): z.MPH[int(r['piece'])]=max(z.MPH.get(int(r['piece']),0),float(r['speed_mph'] or 0))
    return z
def near_lanes(ids,c):   # today's car lanes round the ends only: the whole file is 160 MB
    nd={n for ch in ids for i,_ in (ch[0],ch[-1]) for n in(c.E[i]['a'],c.E[i]['b'])}; I={e['i'] for e in c.E if e['a'] in nd or e['b'] in nd}; f='tmp/near_%08x.txt'%(hash(tuple(sorted(I)))&0xffffffff)
    if not os.path.exists(f):
        with open(f,'w') as h:
            for l in open(TW):
                if int(l[2:l.index(' ',2)]) in I: h.write(l)
    return f
def build(ROADS,curbs,lines=(),mph={},verbose=True,flat=(),wl=300.,noj=(),TWO={}):
    z=base(lines); c=z.c; O={}; CB=[r for f in curbs for r in csv.DictReader(open(f,encoding='utf-8'),delimiter='\t')]; chs={nm:[(i,True) if not isinstance(i,tuple) else i for i in ids] for nm,ids in ROADS.items()}; TWn=near_lanes(list(chs.values()),c)
    for nm,ch in chs.items():
        for (i,f),(j,g) in zip(ch,ch[1:]): assert c.E[i]['b' if f else 'a']==c.E[j]['a' if g else 'b'],(nm,i,j,'do not meet')
        ids={i for i,_ in ch}; m=mph.get(nm) or max(z.MPH.get(i,0) for i in ids) or 35.; r=O[nm]=PF.Road(c,ch,z.P,z.rd,z.LN,m,nm); r.edge=m>=50
        OC=[(float(q['x']),float(q['z'])) for q in CB if q['what']=='curb' and q['edge'].startswith('outer') and 'with the lane' not in q['source'] and int(q['piece']) in ids]; MC=[(float(q['x']),float(q['z'])) for q in CB if q['what']=='curb' and q['edge'].startswith('median') and int(q['piece']) in ids]
        r.shoulder(OC); r.curbs(OC,MC); r.fit(z.LN,c,wl); r.shoulder(OC); MV=r.width_by_curbs(OC,MC); JO=[r.join(c,e,TWn,TODAY) if (nm,e) not in noj else None for e in(0,1)]; r.jo=dict(enumerate(JO))
        F=r.check()
        if verbose: print(r.report()); print('   shoulder: curb %.2f m beyond the outer lane, used %.2f'%(r.shm or 0,r.shR),'| moves over',MV,'| joins',JO,'| kinks',r.kink,'| no street',r.none,flush=True)
        if verbose: print('   links',[(q[0],q[1],q[2],q[3],q[4] and round(q[4])) for q in r.lk])
        if F: print('CHECK %s: %d of %d places fail'%(nm,len(F),int(r.L/3)),' '.join('%d %s %.1f'%f for f in F[::4])[:500],flush=True)
    import twoway as TW2; z.T={}
    for nm,ch in {nm:[(i,True) if not isinstance(i,tuple) else i for i in ids] for nm,ids in TWO.items()}.items():
        for (i,f),(j,g) in zip(ch,ch[1:]): assert c.E[i]['b' if f else 'a']==c.E[j]['a' if g else 'b'],(nm,i,j,'do not meet')
        ids={i for i,_ in ch}; m=mph.get(nm) or max(z.MPH.get(i,0) for i in ids) or 35.; fw=dict(ch); P2=[[],[]]
        for q in CB:   # a curb lies on the right of the first direction or of the other one: by its place beside the piece
            i=int(q['piece'])
            if i not in ids or q['what']!='curb' or not q['edge'].startswith('outer'): continue
            p=np.array([float(q['x']),float(q['z'])]); G=np.array(c.P[i],float)[:,:2]; k=int(np.hypot(*(G-p).T).argmin()); k0,k1=max(0,k-1),min(len(G)-1,k+1); t=G[k1]-G[k0]; left=t[0]*(p-G[k])[1]-t[1]*(p-G[k])[0]>0; P2[1 if left==fw[i] else 0].append(p)
        t=z.T[nm]=TW2.Two(c,ch,z.P,z.rd,z.LN,m,nm,P2); t.shoulders(); t.fitY(); t.done(); t.shoulders()
        for R in(t.A,t.B):
            F=R.check()
            if F: print('CHECK %s: %d of %d places fail'%(R.name,len(F),int(R.L/3)),' '.join('%d %s %.1f'%f for f in F[::4])[:500],flush=True)
        if verbose: print(t.report(),flush=True)
    z.O=O; return z
