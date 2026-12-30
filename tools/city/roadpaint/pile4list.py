# pile4list.py : folders for ONE fresh reader (letter C, folders 41 on), appended to tmp/pile2_list.tsv: what was in B29 to B35 and A30 to A35; the strips of folders 1 to 29 that had no photo; the blind sample, unmarked among them: 45 pieces of reader 2's (15 from B18, 5 each from B14 B16 B17 B19 B23 B26), 15 of reader 1's (A14 to A28). Which is which stands only in tmp/pile4_key.tsv.
import csv,random,collections,re,sys; RND=random.Random(1230); H='C:/Users/mcgee/PSXWork/lanepile/'
T=[r for r in csv.DictReader(open('tmp/pile2_list.tsv',encoding='utf-8'),delimiter='\t') if r['reader'] in 'AB']; F=collections.defaultdict(list); [F[r['reader']+r['folder']].append(r) for r in T]
def ans(f):
    o=collections.defaultdict(list)
    for l in open(H+f+'/answers.txt',encoding='utf-8',errors='replace'):
        q=l.rstrip('\n').split('|')
        if len(q)>5 and q[0].strip().isdigit(): o[int(q[0])].append(q)
    return o
MAIN=[]; seen=set()   # neighbors stay together, folder by folder
for n in range(29,36):
    for h in 'AB':
        if h=='A' and n==29: continue
        for r in F['%s%d'%(h,n)]:
            k=(r['piece'],r['from'])
            if k not in seen: seen.add(k); MAIN.append((r['piece'],r['from'],r['to'],r['kind'],'new'))
NP=[]
for n in range(12,30):
    for h in 'AB':
        try: A=ans('%s%02d'%(h,n))
        except FileNotFoundError: continue
        for i,L in A.items():
            for q in L:
                if q[5].strip()=='no' and re.search(r'no photo|black|dark red|red strip',q[6] if len(q)>6 else '',re.I) and (str(i),q[1]) not in seen: seen.add((str(i),q[1])); NP.append((str(i),q[1],q[2],'nophoto','no photo in %s%02d'%(h,n)))
EXTRA={21:[11235],23:[1279,7444,7445,7446,5055,5056,11471,17281,17282,17304,17305,16334,16335,13391,13392,14366,14367,18258,5042,5048,5815,11250,11253,11259,11260,2439,2911],24:[11246,16341],25:[13399,16400,20656,20655,18546],27:[4628]}
have={int(q[0]) for q in NP}
for f,I in EXTRA.items():
    for i in I:
        if i in have: continue
        for r in F['A%d'%f]:
            if int(r['piece'])==i: NP.append((r['piece'],r['from'],r['to'],'nophoto','no photo in A%d'%f)); break
        else: print('not in the list',f,i)
def pick(f,k):   # pieces with a sure answer, 40 to 290 m, not a control
    A=ans(f); C=[r for r in F[f] if r['kind']!='control' and 40<=float(r['to'])-float(r['from'])<=290 and int(r['piece']) in A and any(q[5].strip()!='no' and q[3]!='crossing' for q in A[int(r['piece'])]) and (r['piece'],r['from']) not in seen]; RND.shuffle(C); return [(r['piece'],r['from'],r['to'],'sample','sample '+f) for r in C[:k]]
S=pick('B18',15)+[q for f in('B14','B16','B17','B19','B23','B26') for q in pick(f,5)]; a=['A%d'%k for k in range(14,29)]; RND.shuffle(a); S+=[q for f in a for q in pick(f,1)]
print(len(MAIN),'new',len(NP),'without a photo before',len(S),'sample',collections.Counter(q[4] for q in S))
rest=NP+S; RND.shuffle(rest); L=list(MAIN); 
for q in rest: L.insert(RND.randrange(len(L)//1+1) if False else RND.randrange(0,max(1,len(MAIN)//3)) if q in S else RND.randrange(len(L)+1),q)   # the sample lies in the first third, so its result comes early
out=[]; f=41; m=0; k=0
for q in L:
    n=float(q[2])-float(q[1])
    if m+n>9800: f+=1; m=0; k=0
    m+=n; k+=1; out.append(('C',f,k,q[0],q[1],q[2],q[3] if q[4]=='new' else 'x')); 
rows=[r for r in open('tmp/pile2_list.tsv',encoding='utf-8').read().split('\n') if r and not r.startswith('C\t')]
open('tmp/pile2_list.tsv','w',encoding='utf-8',newline='\n').write('\n'.join(rows+['\t'.join(map(str,q)) for q in out])+'\n'); open('tmp/pile4_key.tsv','w',newline='\n').write('piece\tfrom\tto\twhat\n'+''.join('\t'.join((q[0],q[1],q[2],q[4]))+'\n' for q in L)); print('folders C41 to C%d'%f, '%.1f km'%(sum(float(q[2])-float(q[1]) for q in L)/1000))
