# cityrd.py OUT.txt : the readers' answers of the whole pile (A, B, C; race7 first) as one readings file for profile.Read; what nobody read for sure gets the lanes of today's map, marked M. (readings: not in the repo)
import sys,glob,collections; OUT=sys.argv[1]; sys.path[:0]=['.']; import street as St; from csv import DictReader
c=St.City('C:/Users/mcgee/PSXWork/city1/root0/Assets/PSXRacing/Resources/charlotte_city.bytes'); P='C:/Users/mcgee/PSXWork/lanepile/'; R=collections.defaultdict(list)
def one(t,sg): a,b,r=[int(z) for z in t.split()]; return ' '.join([sg+'l']*a+[sg]*b+[sg+'r']*r) if sg=='>' else ' '.join([sg+'r']*r+[sg]*b+[sg+'l']*a)
for l in open('rd10/race7.txt',encoding='utf-8'):
    q=l.rstrip('\n').split('|')
    if len(q)>4 and q[0].isdigit() and int(q[0])<len(c.P) and (q[3].strip()=='J' or q[4].strip()[:1]=='S'): R[int(q[0])].append((float(q[1]),float(q[2]),q[3].strip(),'S'))
have=set(R)
for w in 'ABC':
    new=collections.defaultdict(list)
    for f in sorted(glob.glob(P+w+'[0-9]*/answers.txt')):
        for l in open(f,encoding='utf-8-sig',errors='replace'):
            q=[z.strip() for z in l.rstrip('\n').split('|')]
            if len(q)<6 or not q[0].isdigit(): continue
            i=int(q[0])
            if i>=len(c.P) or i in have: continue
            a,b=float(q[1]),float(q[2]); n=(q[6] if len(q)>6 else '').lower()
            if q[3].lower().startswith('cross'): new[i].append((a,b,'J','S')); continue
            if not q[5].lower().startswith('yes'): continue
            ow=c.E[i]['oneway']
            if not ow and q[4] in('-',''): continue
            try: x=(('' if ow else one(q[4],'<'))+(' C' if 'middle lane' in n else ' Y' if 'hatched' in n else '')+' '+one(q[3],'>')).strip()
            except ValueError: continue
            new[i].append((a,b,x+(' ##' if ow else ''),'S'))
    for i,v in new.items(): R[i]=v
    have|=set(new)
S=collections.defaultdict(list); [S[int(q['piece'])].append(q) for q in DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t')]
h=open(OUT,'w',encoding='utf-8',newline='\n'); n=[0,0]
for i in range(len(c.P)):
    e=c.E[i]; L=e['length']; cov=sorted((a,b) for a,b,_,_ in R.get(i,())); [h.write('%d|%.1f|%.1f|%s|%s|\n'%(i,*z)) for z in R.get(i,())]; n[0]+=len(R.get(i,())); p=0.; gaps=[]
    for a,b in cov:
        if a>p+3: gaps.append((p,a))
        p=max(p,b)
    if L>p+3 or not cov: gaps.append((p,L))
    q=next((q for q in S.get(i,()) if q['map_a_to_b']),None); f=int(q['map_a_to_b']) if q else e['lanes'] if e['oneway'] else (e['lanes']+1)//2; k=0 if e['oneway'] else int(q['map_b_to_a']) if q and q['map_b_to_a'] else e['lanes']//2; m=bool(q and q['map_center'] not in('','0'))
    x=((' '.join(['<']*k)+(' C' if m else '')+' ') if not e['oneway'] else '')+' '.join(['>']*max(1,f))+(' ##' if e['oneway'] else '')
    for a,b in gaps: h.write('%d|%.1f|%.1f|%s|M|\n'%(i,a,b,x)); n[1]+=1
print('lines read',n[0],'from the map',n[1],'pieces read',len(R))
