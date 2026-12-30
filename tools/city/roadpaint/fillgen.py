# fillgen.py GROUPS : filling rule in its final form. The through lanes are carried from the nearest sure place of the same roadway with the same number of THROUGH lanes; turn lanes may differ (they are laid beside them at the usual width).
# Counts only when curb side and median side give the same place (0.3 m), or when a sure place on each side gives the same place (0.3 m).
import sys; sys.argv=['x']+sys.argv[1:]; exec(open('fillmix.py',encoding='utf-8').read().split("RU=[(")[0])
NS=[o for o in D if not o['sure'] and o['N'] and o['N']>1 and o['curb'] is not None and o['lines']]; NA=[o for o in D if not o['sure'] and o['lines']]; BT=collections.defaultdict(list)
for o in SU: BT[o['ch'],o['n'][1]].append(o)
def bounds(r):   # boundaries of the through lanes, from the curb inwards
    l,s,t=r['n']; T=list(r['T']); w=FT[r['street']][3]; q=T[t:t+s-1]; a=T[t-1] if t else (q[0]-w if q else T[0]-w if l else None); b=T[t+s-1] if l else (q[-1]+w if q else T[-1]+w)
    if a is None: a=b-w
    return [a]+q+[b]
def lay(o,B):
    l,s,t=o['n']; w=FT[o['street']][3]; return [B[0]-w*k for k in range(t-1,0,-1)]+([B[0]] if t else [])+B[1:-1]+([B[-1]] if l else [])+[B[-1]+w*k for k in range(1,l)]
def give(o,r):   # (from the curb, from the median)
    if r['n'][1]!=o['n'][1] or not r['n'][1]: return None,None
    B=bounds(r); w=FT[o['street']][3]; gR,gM,gY,_=FT[o['street']]; pc=pm=None; same_m=o['m'] is not None and r['m'] is not None and r['cm']==o['cm']
    # a different number of turn lanes at the curb: that side is moved by the usual width per lane
    dt=o['n'][2]-r['n'][2]; dl=o['n'][0]-r['n'][0]; pc=[x+dt*w for x in B]; pm=[x+o['m']-r['m']-dl*w for x in B] if same_m else None
    return lay(o,pc),lay(o,pm) if pm else None
def cand(o,lo,hi): return sorted((r for r in BT[o['ch'],o['n'][1]] if r is not o and lo<abs(r['x']-o['x'])<=hi),key=lambda r:abs(r['x']-o['x']))
def F(o,lo,hi,t=.3):   # -> (lines, rule)
    if not o['N'] or not o['n'][1]: return None,''
    R=cand(o,lo,hi)
    for r in R[:4]:
        p,q=give(o,r)
        if agree(p,q,t): return (np.array(p)+np.array(q))/2,'curb and median agree'
    a=next((r for r in R if r['x']<o['x']),None); b=next((r for r in R if r['x']>o['x']),None)
    if a and b:
        p,q=give(o,a)[0],give(o,b)[0]; f=(o['x']-a['x'])/(b['x']-a['x'])
        if a['n'][2]==o['n'][2]==b['n'][2] and agree(p,q,t): return np.array(p)*(1-f)+np.array(q)*f,'two sure places, curb'
        p,q=give(o,a)[1],give(o,b)[1]
        if a['n'][0]==o['n'][0]==b['n'][0] and agree(p,q,t): return np.array(p)*(1-f)+np.array(q)*f,'two sure places, median'
    return None,''
if __name__=='__main__':
    KS=['ALL','plain stretch','within 60 m of a stop bar','beside parking or a bicycle lane','beside an exit','curve (radius under 400 m)']; print('not sure %d, number and curb known %d'%(len(NA),len(NS)))
    for hi in(60,120,250,500,1000):
        P={id(o):F(o,30,hi) for o in SU}; Q={id(o):F(o,0,hi) for o in NS}; print('up to %d m'%hi)
        for k in KS+['curb both sides','curb one side','with a turn lane','curb and median agree','two sure places, curb','two sure places, median']:
            if hi!=250 and k!='ALL': continue
            g=lambda o,z:k=='ALL' or k in o['k'] or k==z[1] or k=='curb both sides' and o['both'] or k=='curb one side' and not o['both'] or k=='with a turn lane' and o['n'][0]+o['n'][2]>0
            e=np.array([dev(o,P[id(o)][0]) for o in SU if P[id(o)][0] is not None and g(o,P[id(o)])]); n=sum(g(o,P[id(o)]) for o in SU); u=sum(Q[id(o)][0] is not None and g(o,Q[id(o)]) for o in NS); v=sum(g(o,Q[id(o)]) for o in NS)
            print('  %-32s sure places %4d of %4d | in 0.6 %5.1f%% | over 1.2 %4.1f%% (%d) || not sure reached %4d of %4d (%.0f%%)'%(k,len(e),n,100*(e<=.6).mean() if len(e) else 0,100*(e>1.2).mean() if len(e) else 0,(e>1.2).sum(),u,v,100*u/max(1,v)))
