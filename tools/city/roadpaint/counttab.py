# counttab.py OUT.tsv : ONE table of the lanes of every street piece: readers' photo counts first, then the state table where it agrees with the map. Prints how right the state table is on what the readers read.
import sys,collections,csv
ST='C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv'; KEY='tmp/pile_key.tsv'
def rows(f,src):
    o=[]
    for l in open(f,encoding='utf-8-sig'):
        q=l.rstrip('\n').split('|')
        if len(q)<5 or not q[0].strip().isdigit(): continue
        o.append((int(q[0]),float(q[1]),float(q[2]),q[3].split('##')[0].split(),q[4].strip()[:1],q[5] if len(q)>5 else '',src))
    return o
def cnt(x):   # through a>b, left, right | through b>a, left, right | middle
    if x and x[0]=='J': return 'J'
    x=[z.strip('()') for z in x]; c=lambda s:sum(z==s for z in x); mid='center lane' if any(z.startswith('C') for z in x) else 'hatched' if any(z.startswith('Y') for z in x) else ''
    return (c('>'),c('>l'),c('>r'),c('<'),c('<l'),c('<r'),mid)
A,B,R=rows('rd10/pile_a.txt','reader 1'),rows('rd10/pile_b.txt','reader 2'),rows('rd10/race7.txt','two readers')
def fix(r):   # settled rule: a bus lane counts as a through lane
    i,a,b,x,g,n,s=r
    if 'bus lane' in n.lower() and 'not counted' in n.lower(): x=x+['>']; n+=' / bus lane counted'
    return (i,a,b,x,g,n,s)
B=[fix(r) for r in B]; have=set(); T=[]
for S in(R,A,B):
    new={r[0] for r in S}-have; T+=[r for r in S if r[0] in new]; have|=new
stt={}
for q in csv.DictReader(open(ST,encoding='utf-8'),delimiter='\t'): stt.setdefault(int(q['piece']),[]).append(q)
num=lambda v:int(float(v)) if v not in('',None) else None
ok=collections.defaultdict(lambda:[0,0,0]); why=collections.Counter()
for i,a,b,x,g,n,s in T:
    c=cnt(x)
    if c=='J' or g=='L': continue
    for q in stt.get(i,[]):
        u,v=max(a,float(q['from_m'])),min(b,float(q['to_m']))
        if v-u<1: continue
        f,t=num(q['use_a_to_b']),num(q['use_b_to_a']); w=q['witness']; k=(w,q['class']); 
        if f is None: ok[k][2]+=v-u; continue
        r=(f==c[0]) and (q['oneway']=='1' or t is None or t==c[3]); ok[k][0]+=(v-u)*r; ok[k][1]+=v-u
        if not r: why[w,'one-way' if q['oneway']=='1' else 'two-way',(f-c[0]) if q['oneway']=='1' else (f+(t or 0)-c[0]-c[3])]+=v-u
W=collections.defaultdict(lambda:[0,0])
for (w,c),(r,m,_) in ok.items(): W[w][0]+=r; W[w][1]+=m
for w,(r,m) in sorted(W.items()):
    if m: print('%-15s read %6.1f mi, through lanes right on %.1f %%'%(w,m/1609.34,100*r/m),' by class:',{c:'%.0f %% of %.1f'%(100*z[0]/z[1],z[1]/1609.34) for (ww,c),z in sorted(ok.items()) if ww==w and z[1]>400})
for k,m in why.most_common(14): print('   wrong: %s %s, table minus photo %+d: %.1f mi'%(*k,m/1609.34))
with open(sys.argv[1],'w',encoding='utf-8') as h:
    print('piece\tfrom_m\tto_m\tthrough_ab\tleft_ab\tright_ab\tthrough_ba\tleft_ba\tright_ba\tmiddle\tsure\tsource\tremark',file=h); m=collections.Counter()
    for i,a,b,x,g,n,s in T:
        c=cnt(x); print(i,'%.1f'%a,'%.1f'%b,*(('crossing',)+('',)*6 if c=='J' else c),'no' if g=='L' else 'yes','photo, '+s,n,sep='\t',file=h); m['photo, '+('not sure' if g=='L' else 'sure')]+=b-a
    for i,Q in stt.items():
        if i in have: continue
        for q in Q:
            w=q['witness']; print(i,q['from_m'],q['to_m'],q['use_a_to_b'],'?','?',q['use_b_to_a'],'?','?','center lane' if q['use_center_lane'] not in('','0') else '','yes' if w=='agree' else 'no',w,'',sep='\t',file=h); m[w]+=float(q['to_m'])-float(q['from_m'])
print({k:'%.0f mi'%(v/1609.34) for k,v in m.items()})
