# fillout.py OUT.tsv [SMIN=1.5] : final filling rule. A not-sure place counts as "filled" when the photo's own stripe (not sure by itself, strength of the weakest line at least SMIN) and the place that follows from curb and median agree within 0.3 m:
#   K1 the last sure reading carried on (fillgen.F, up to 250 m)   K2 equal widths between curb and median/yellow   K3 one side only (sure reading carried from the curb or the median, or usual width from the curb)
# not under or on a bridge. Prints the whole length of the nine streets, Eastway and the race routes by class.
import sys; OUT=sys.argv[1]; SMIN=float(sys.argv[2]) if len(sys.argv)>2 else 1.5; sys.argv=['x','nine,eastway,race']; exec(open('fillgen.py',encoding='utf-8').read().split("if __name__=='__main__':")[0])
import csv,streetnum as S; c=S.city()
ST={(g,int(r['edge']),float(r['s_from_a_m']),r['direction']=='ab'):float(r['strength_of_weakest']) for g,f in(('nine','tmp/pl9_all.tsv'),('eastway','C:/Users/mcgee/PSXWork/batch1/from_lanes/eastway_lines_photo3.tsv'),('race','tmp/race_lines_d.tsv')) for r in csv.DictReader(open(f,encoding='utf-8'),delimiter='\t')}
CE=60.; GD=collections.defaultdict(list)   # segments of all pieces, for bridges: a piece that crosses without a common node
for j,P in enumerate(c.P):
    for a,b in zip(P,P[1:]):
        for t in np.linspace(0,1,2+int(np.hypot(*(b-a))//CE)): GD[int((a+(b-a)*t)[0]//CE),int((a+(b-a)*t)[1]//CE)].append((j,a,b))
def crossings(i):
    P=c.P[i]; s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; o=[]; ab=set(c.ab[i])
    for k,(a,b) in enumerate(zip(P,P[1:])):
        L=np.hypot(*(b-a)); 
        for q in {(int((a+(b-a)*t)[0]//CE),int((a+(b-a)*t)[1]//CE)) for t in np.linspace(0,1,2+int(L//CE))}:
            for j,u,v in GD[q]:
                if j==i or ab&set(c.ab[j]): continue
                d=b-a; e=v-u; D=d[0]*e[1]-d[1]*e[0]
                if abs(D)<1e-9: continue
                w=u-a; t=(w[0]*e[1]-w[1]*e[0])/D; r=(w[0]*d[1]-w[1]*d[0])/D
                if 0<=t<=1 and 0<=r<=1: o.append(s[k]+t*L)
    return o
BR={}
def bridge(o): 
    if o['i'] not in BR: BR[o['i']]=crossings(o['i'])
    return any(abs(z-o['s'])<16 for z in BR[o['i']])
def reading(o): return o['T'] if o.get('T') and len(o['T'])==o['N']-1 else None
def rule(o):   # class and lines
    t=reading(o); 
    if t is None: return '',None
    if bridge(o): return 'bridge',None
    if ST[o['g'],o['i'],o['s'],o['d']]<SMIN: return 'weak',None
    mid=lambda p:(np.array(p)+np.array(t))/2
    p,w=F(o,0,250)
    if p is not None and dev(o,p)<=.3: return 'K1',mid(p)
    p=A(o,'A1')
    if p is not None and dev(o,p)<=.3: return 'K2',mid(p)
    if o['why']=='another line beside': return 'open',None   # only one side known and one more stripe at a lane's distance: the number of lanes may be short (13619: 5 painted, 4 read)
    for r in cand(o,0,250)[:2]:
        for p in give(o,r):
            if p is not None and dev(o,p)<=.3: return 'K3',mid(p)
    p=A(o,'Ac')
    if p is not None and dev(o,p)<=.3: return 'K4',mid(p)
    return 'open',None
if __name__=='__main__':
    ids={'nine':[e['i'] for e in c.E if e['name'] in('Providence Road','South Tryon Street','Albemarle Road','University City Boulevard','Wilkinson Boulevard','Brookshire Boulevard','North Tryon Street','Sharon Road','Park Road') and not e['link']],'eastway':[e['i'] for e in c.E if e['name']=='Eastway Drive' and not e['link']],'race':[int(z) for z in open('cars_race.txt').read().replace(',',' ').split()]}
    RD={(o['g'],o['i'],o['s'],o['d']):o for o in D}; ROW=[]
    for g,I in ids.items():
        AA=S.mine(c,I); K=collections.Counter(); B=0
        for i in I:
            L=c.L[i]; m=max(1,int(round(L/12))); ow=c.E[i]['oneway']; A_=AA[i]
            for j in range(m):
                s0=round((j+.5)*L/m,1); rr=A_[min(len(A_)-1,int((j+.5)*L/m/L*len(A_)))]
                for d in((True,) if ow else(True,False)):
                    B+=L/m; x=rr[0] if d else rr[1]; o=RD.get((g,i,s0,d))
                    if o and o['sure']: k='sure'
                    elif x=='X' or x is not None and sum(x)<2: k='nothing to read (crossing, one lane)'
                    elif x is None: k='number of lanes not read'
                    elif o is None: k='yellow line not found'
                    elif not o['N'] or o['curb'] is None: k='no curb'
                    else:
                        k,p=rule(o); k=k or 'open'
                        if p is not None: ROW.append((g,i,s0,'ab' if d else 'ba',k,' '.join('%+.2f'%v for v in sorted((o['curb']+z if d else o['curb']-z for z in p),reverse=True))))
                    K[k]+=L/m
        print('%s: %.2f km of roadway (each direction of a two-way piece counts) | '%(g,B/1000)+' | '.join('%s %.2f km %.1f %%'%(k,v/1000,100*v/B) for k,v in sorted(K.items(),key=lambda z:-z[1])))
    csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('group','piece','s_from_a_m','direction','class','lines_between_lanes_m')]+ROW); print(len(ROW),'filled places')
