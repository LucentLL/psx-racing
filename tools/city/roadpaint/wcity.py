# wcity.py OUT.tsv : whole city, meter by meter: which lane count a street gets (photo readings marked yes, else as today), and how many miles change. Rule of 12-30: two sure readings that differ = as today; the state table only confirms
import sys,csv,glob,re,collections; OUT=sys.argv[1]; sys.path[:0]=['.']; import street as St
c=St.City('C:/Users/mcgee/PSXWork/city1/root0/Assets/PSXRacing/Resources/charlotte_city.bytes'); P='C:/Users/mcgee/PSXWork/lanepile/'; new_=collections.Counter(); CL={0:'residential',1:'small',2:'secondary',3:'primary',4:'trunk',5:'freeway + ramps'}
NEWER={10210,961,9475,8037,8038,9432,14287,14288,18879,8022,8025,8026,8027,8028,8029,8030,8031,8382}; bad=0
R=collections.defaultdict(list)   # piece -> [(from,to,(through ab, through ba or None),(turn lanes ab, ba),middle,source)]
def three(t):
    a=t.split(); return tuple(int(x) for x in a) if len(a)==3 and all(x.isdigit() for x in a) else None
for f in sorted(glob.glob(P+'[ABC][0-9]*/answers.txt')):
    w=f.replace(chr(92),'/').split('/')[-2][0]
    for l in open(f,encoding='utf-8-sig',errors='replace'):
        q=[z.strip() for z in l.rstrip('\n').split('|')]
        if len(q)<6 or not q[0].isdigit(): bad+=bool(l.strip()); continue
        try: i,a,b=int(q[0]),float(q[1]),float(q[2])
        except ValueError: bad+=1; continue
        if i>=len(c.P): new_[i]+=b-a; continue   # a piece the city got after today's game
        if q[3].lower().startswith('cross'): R[i].append((a,b,'J',None,'',w)); continue
        if not q[5].lower().startswith('yes'): R[i].append((a,b,None,None,'',w)); continue
        x=three(q[3]); y=three(q[4]) if q[4] not in('-','') else None; n=(q[6] if len(q)>6 else '').lower()
        if x is None: bad+=1; continue
        ow=c.E[i]['oneway']
        if not ow and y is None: R[i].append((a,b,'1side',None,'',w)); continue   # a two-way street of the map where the reader saw a curb or grass between: only one side read
        R[i].append((a,b,(x[1],None if ow else (y[1] if y else 0)),(x[0]+x[2],(y[0]+y[2]) if y else 0),'C' if 'middle lane' in n else 'Y' if 'hatched' in n else '',w))
for l in open('rd10/race7.txt',encoding='utf-8'):
    q=l.rstrip('\n').split('|')
    if len(q)<5 or not q[0].isdigit(): continue
    i,a,b=int(q[0]),float(q[1]),float(q[2])
    if i>=len(c.P): new_[i]+=b-a; continue
    t=q[3].split('##')[0].split()
    if q[3].strip()=='J': R[i].append((a,b,'J',None,'','R')); continue
    if q[4].strip()[:1]!='S': continue
    t=[z.strip('()') for z in t]; k=lambda s:sum(z==s for z in t); R[i].append((a,b,(k('>'),None if c.E[i]['oneway'] else k('<')),(k('>l')+k('>r'),k('<l')+k('<r')),'C' if any(z[0]=='C' for z in t) else 'Y' if any(z[0]=='Y' for z in t) else '','R'))
S=collections.defaultdict(list)
for q in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t'): S[int(q['piece'])].append(q)
L_=St.Lanes('C:/Users/mcgee/PSXWork/city1/root0/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes').r; pc=lambda v:bin(v).count('1')
num=lambda v:int(float(v)) if v not in('',None) else None
M=collections.defaultdict(collections.Counter); D=collections.Counter(); T=[]
for i in range(len(c.P)):
    e=c.E[i]; L=e['length']; n=max(1,int(round(L))); st=S.get(i,[]); lk=e.get('link'); k=CL.get(e['cls'],'other')+(' ramps' if lk and e['cls']!=5 else ''); prev=None
    for m in range(n):
        x=m+.5; q=next((q for q in st if float(q['from_m'])<=x<=float(q['to_m'])+.5),None); mp=(num(q['map_a_to_b']),None if e['oneway'] else num(q['map_b_to_a']),num(q['map_center']) or 0) if q and q['map_a_to_b'] else None
        if mp is None: mp=(e['lanes'],None,0) if e['oneway'] else ((e['lanes']+1)//2,e['lanes']//2,0)
        rec=L_[i]; tn=(0,0); had=False
        if len(rec)>8 and rec[2]&8: had=True; nf,nb,ce,tf,tb=rec[3:8]; tn=(pc(tf),pc(tb)); mp=(nf,None if e['oneway'] else nb,int((ce&15)==2))   # today's plan has a lane set of its own: all lanes of a direction, turn lanes in the mask
        r=[z for z in R.get(i,()) if z[0]-.6<=x<=z[1]+.6]; J=any(z[2]=='J' for z in r); y=[z for z in r if z[2] not in('J',None,'1side')]; u={(z[2],z[4]=='C') for z in y}; new=None
        if i in NEWER: what='newer than the photo, as today'
        elif J and not y: what='inside a crossing'
        elif len(u)>1: what='two sure readings differ, as today'
        elif len(u)==1:
            z=y[0]; new=z[2]; mid=z[4]; ow=e['oneway']; al=(new[0]+z[3][0],None if ow else new[1]+z[3][1]); th=(mp[0]-tn[0],None if ow else (mp[1] or 0)-tn[1]); same=new[0]==th[0] and (ow or new[1]==th[1]); al_=al[0]==mp[0] and (ow or al[1]==mp[1]); sm=(mid=='C')==bool(mp[2])
            what='photo sure, count and middle as today' if same and sm else 'photo sure, all lanes as today, only their use differs' if not same and al_ else 'photo sure, NEW lane count' if not same and al!=mp[:2] and new!=mp[:2] else 'photo sure, through lanes as today, turn lanes on top' if not same else 'photo sure, NEW middle lane'
            if what.endswith('NEW lane count'): D[(new[0]-th[0]) if ow else sum(new)-sum(v or 0 for v in th)]+=1
        elif any(z[2]=='1side' for z in r): what='two-way in the map, only one side read, as today'
        elif r: what='read, not sure, as today'
        else: what='not read, state table = map' if q and q['witness']=='agree' else 'not read, state table differs' if q and q['witness']=='state over map' else 'not read, no witness'
        M[k][what]+=1/1609.34; key=(what,new,y[0][4] if new else '',mp)
        if key!=prev: T.append([i,m,m+1,k,what,new,y[0][4] if new else '',mp]); prev=key
        else: T[-1][2]=m+1
with open(OUT,'w',encoding='utf-8',newline='\n') as h:
    print('piece\tfrom_m\tto_m\tclass\twhat\tthrough_ab\tthrough_ba\tmiddle\tmap_ab\tmap_ba\tmap_center',file=h)
    for i,a,b,k,w,nw,md,mp in T: print(i,a,b,k,w,*(nw if nw else ('','')),md,*mp,sep='\t',file=h)
W=sorted({w for v in M.values() for w in v}); K=sorted(M,key=lambda k:-sum(M[k].values()))
print('unreadable lines',bad,'| read on pieces that are not in the game of today: %d, %.1f mi'%(len(new_),sum(new_.values())/1609.34)); K=[k for k in('secondary','primary','trunk','small','freeway + ramps')]+['residential']; print('%-52s'%'miles',*('%11s'%k[:11] for k in K),'%11s'%'MAIN')
for w in W: print('%-52s'%w[:52],*('%11.1f'%M[k][w] for k in K),'%11.1f'%sum(M[k][w] for k in K[:3]))
print('%-52s'%'all',*('%11.1f'%sum(M[k].values()) for k in K),'%11.1f'%sum(sum(M[k].values()) for k in K[:3])); print('new count minus map, miles:',{k:round(v/1609.34,1) for k,v in sorted(D.items())})
