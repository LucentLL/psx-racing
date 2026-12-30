# fillrule.py [GROUPS=nine,eastway] : hide the sure line readings and predict every lane line from what is known everywhere (fillbase.py). Limit: 95 % of the places within 0.6 m, none over 1.2 m.
# o = meters from the outer curb towards the middle; m = the median's edge (one way) or the own side's yellow line (two ways), same measure.
# A0 equal widths between curb and median; A1 the same with a gutter strip taken off at the curb (gR) and at a curbed median (gM), learned on the OTHER streets; Ac one usual lane width from the curb; Am from the median.
# B the last sure reading of the same lanes on the same roadway carried on: Bc by its offset from the curb, Bm from the median, Bb both in proportion.
import pickle,sys,collections,numpy as np
GR=(sys.argv[1] if len(sys.argv)>1 else 'nine,eastway').split(','); D=[o for o in pickle.load(open('tmp/fill_base.pkl','rb')) if o['g'] in GR]
def prep(o):
    n=o['n']; o['N']=sum(n) if n and n!='X' else None; d=o['d']; ow=o['ow']; le,ri,y=o['le'],o['ri'],o['yel']; o['curb']=ri if d else le; o['C']='C' in o['tok']; o['m']=None; o['cm']=None; o['both']=le is not None and ri is not None
    if o['curb'] is None: return
    if ow: o['m']=None if le is None else le-ri; o['cm']=True
    elif y is not None:
        e=y; 
        if o['C'] and o['both'] and o['N'] and o['nother'] and o['nother']!='X':   # middle lane: the yellow line that was read is one of the two; which one, says the width
            a,b=(sum(o['n']),sum(o['nother'])) if d else (sum(o['nother']),sum(o['n'])); w=(le-ri)/(a+b+1); r,l=ri+a*w,ri+(a+1)*w; right=abs(y-r)<=abs(y-l); e=y if right==d else (y+3.5 if right else y-3.5)
        o['m']=(e-ri) if d else (le-e); o['cm']=False
    o['T']=sorted((v-ri) if d else (le-v) for v in o['lines'])
for o in D: prep(o)
def kinds(o):
    k=[]; w=lambda z,a:z is not None and z<=a
    if w(o['sig'],60): k.append('within 60 m of a stop bar')
    if any(t[0]=='P' or t=='b' for t in o['tok']): k.append('beside parking or a bicycle lane')
    if 'e' in o['tok'] or w(o['ex'],60) or w(o['exb'],60): k.append('beside an exit')
    if o['turn']>8.6: k.append('curve (radius under 400 m)')
    return k or ['plain stretch']
for o in D: o['k']=kinds(o)
SU=[o for o in D if o['sure'] and o['N'] and o.get('T') and len(o['T'])==o['N']-1]
print('places with a sure reading %d; with number of lanes, curb and right number of lines %d (%.0f %%); median or yellow known %d'%(sum(o['sure'] for o in D),len(SU),100*len(SU)/max(1,sum(o['sure'] for o in D)),sum(o['m'] is not None for o in SU)))
def fit(S):   # strip beside the curb, beside a curbed median, usual width: medians over the sure places
    S2=[o for o in S if o['m'] is not None]; w=np.median(np.concatenate([np.diff(o['T']) for o in S if len(o['T'])>1]))
    gR=np.median([o['T'][0] for o in S])-w; gM=np.median([o['m']-o['T'][-1] for o in S2 if o['cm']])-w if any(o['cm'] for o in S2) else 0; gY=np.median([o['m']-o['T'][-1] for o in S2 if not o['cm']])-w if any(not o['cm'] for o in S2) else 0; return gR,gM,gY,w
FT={s:fit([o for o in SU if o['street']!=s]) for s in {o['street'] for o in D}}; print('strip at the curb %.2f, at a curbed median %.2f, at the yellow line %.2f, usual lane %.2f m (all places)'%fit(SU))
def A(o,way):
    n=o['N']; k=np.arange(1,n); m=o['m']; gR,gM,gY,w=FT[o['street']]; g=gM if o['cm'] else gY
    if way=='Ac': return gR+k*w
    if m is None: return None
    if way=='A0': return k*m/n
    if way=='A1': return gR+k*(m-gR-g)/n
    if way=='Am': return m-g-(n-k)*w
BY=collections.defaultdict(list)
for o in SU: BY[o['ch'],o['n']].append(o)
def refs(o,lo,hi): return sorted((r for r in BY[o['ch'],o['n']] if r is not o and lo<abs(r['x']-o['x'])<=hi),key=lambda r:abs(r['x']-o['x']))
def carry(o,r,way):
    T=np.array(r['T'])
    if way=='Bc': return T
    if o['m'] is None or r['m'] is None or r['cm']!=o['cm']: return None
    return T+o['m']-r['m'] if way=='Bm' else T*o['m']/r['m']
def dev(o,p): return float(np.abs(np.array(p)-np.array(o['T'])).max())
def line(name,E,base): 
    e=np.array(E); return '%-34s %5d of %5d | %5.1f %% | %5.1f %% | %.2f'%(name,len(e),base,100*(e<=.6).mean(),100*(e>1.2).mean(),np.median(e)) if len(e) else '%-34s     0 of %5d'%(name,base)
if __name__=='__main__':
    KS=['ALL','plain stretch','within 60 m of a stop bar','beside parking or a bicycle lane','beside an exit','curve (radius under 400 m)']; H='%-34s %14s | within 0.6 | over 1.2 | median m'%('','places')
    for w in('A0','A1','Ac','Am'):
        print('\nWAY %s\n%s'%({'A0':'A0 equal widths curb to median','A1':'A1 equal widths, gutter strips taken off','Ac':'Ac usual width from the curb','Am':'Am usual width from the median/yellow'}[w],H))
        for k in KS:
            for sd,nm in((None,''),(True,' curb both sides'),(False,' curb one side')):
                S1=[o for o in SU if (k=='ALL' or k in o['k']) and (sd is None or o['both']==sd)]
                if sd is not None and k not in('ALL','plain stretch'): continue
                print(line(k[:24]+nm,[dev(o,p) for o in S1 for p in [A(o,w)] if p is not None],len(S1)))
    for w in('Bc','Bm','Bb'):
        print('\nWAY %s carried from the nearest sure reading at a distance of\n%s'%(w,H))
        for lo,hi in((0,30),(30,60),(60,120),(120,250)):
            for k in KS if hi in(30,120) else KS[:2]:
                S1=[o for o in SU if k=='ALL' or k in o['k']]; print(line('%d-%d m %s'%(lo,hi,k[:24]),[dev(o,p) for o in S1 for r in refs(o,lo,hi)[:1] for p in [carry(o,r,w)] if p is not None],len(S1)))
