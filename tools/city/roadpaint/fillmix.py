# fillmix.py : two ways of filling that agree with each other (fillrule.py): share right at the sure places, and how many of the "not sure" places each rule reaches
import sys; sys.argv=['x']+sys.argv[1:]; exec(open('fillrule.py',encoding='utf-8').read().split("if __name__=='__main__':")[0])
def side(o,lo,hi):   # nearest sure place before and behind, same lanes, same roadway
    R=refs(o,lo,hi); a=[r for r in R if r['x']<o['x']]; b=[r for r in R if r['x']>o['x']]; return (a[0] if a else None),(b[0] if b else None)
agree=lambda p,q,t:p is not None and q is not None and np.abs(np.array(p)-np.array(q)).max()<=t
def two(o,lo,hi,way,t=.3):
    a,b=side(o,lo,hi)
    if not a or not b: return None
    p,q=carry(o,a,way),carry(o,b,way)
    if not agree(p,q,t): return None
    f=(o['x']-a['x'])/(b['x']-a['x']); return np.array(p)*(1-f)+np.array(q)*f
def one(o,lo,hi,way): r=refs(o,lo,hi)[:1]; return carry(o,r[0],way) if r else None
def fits(o,t): 
    p,q,r=A(o,'A1'),A(o,'Ac'),A(o,'Am'); return p if agree(p,q,t) and agree(p,r,t) else None
def mean(p,q,t): return (np.array(p)+np.array(q))/2 if agree(p,q,t) else None
RU=[('width fits the number within 0.3',lambda o,lo:fits(o,.3)),('width fits within 0.5',lambda o,lo:fits(o,.5))]
for hi in(60,120,250):
    RU+=[('between two alike, curb, %d m'%hi,lambda o,lo,hi=hi:two(o,lo,hi,'Bc')),('between two alike, both, %d m'%hi,lambda o,lo,hi=hi:two(o,lo,hi,'Bb')),('one behind + A1 agree .3, %d m'%hi,lambda o,lo,hi=hi:mean(one(o,lo,hi,'Bc'),A(o,'A1'),.3)),('Bc and Bm agree .3, %d m'%hi,lambda o,lo,hi=hi:mean(one(o,lo,hi,'Bc'),one(o,lo,hi,'Bm'),.3)),('Bc and Bm agree .15, %d m'%hi,lambda o,lo,hi=hi:mean(one(o,lo,hi,'Bc'),one(o,lo,hi,'Bm'),.15))]
NS=[o for o in D if not o['sure'] and o['N'] and o['N']>1 and o['curb'] is not None and o['lines']]; NA=[o for o in D if not o['sure'] and o['lines']]
if __name__=='__main__':
    print('not sure places %d, of them with number and curb known %d'%(len(NA),len(NS)))
    print('%-34s | sure places hidden (own neighbours to 30 m left out) | not sure places reached\n%-34s | %6s %7s %7s | %5s %5s'%('','','places','in .6','ov 1.2','n','%'))
    for nm,f in RU:
        e=[dev(o,p) for o in SU for p in [f(o,30)] if p is not None]; e=np.array(e); u=sum(f(o,0) is not None for o in NS); print('%-34s | %6d %6.1f%% %6.1f%% | %5d %4.0f%%'%(nm,len(e),100*(e<=.6).mean(),100*(e>1.2).mean(),u,100*u/len(NA)))
