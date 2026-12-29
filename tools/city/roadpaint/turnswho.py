# turnswho.py turnslist.tsv OUT.tsv : every road whose NUMBER of lanes the map has right but whose turn-only lanes the read plan has otherwise: today | read, and what each one rests on (photo by two readers, photo by one, drawn on the photo in a traced place, map only)
import sys,csv,os,glob,collections; TL,OUT=sys.argv[1:3]; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
import street as ST
BL=collections.defaultdict(list)
for k in range(1,8):
    key={r.split('\t')[0]:r.rstrip('\n').split('\t') for r in open('tmp/blind_key%s.tsv'%('' if k==1 else k))}
    for r in csv.DictReader(open('tmp/blind_table%d.tsv'%k,encoding='utf-8'),delimiter='\t'):
        q=key.get(r['stretch'])
        if q: BL[int(q[1])].append((float(q[2]),float(q[3]),r))
bits=lambda m,n:'%s left, %s right'%(sum(1 for i in range(n) if m>>i&1 and i<n-1-i),sum(1 for i in range(n) if m>>i&1 and i>n-1-i))
def lr(m,n): return sum(1 for i in range(n) if m>>i&1 and i<n-1-i),sum(1 for i in range(n) if m>>i&1 and i>n-1-i)
def tag(s):
    if s in('-',''): return '-'
    o=[]
    for q in map(int,s.split(',')): o.append((''.join(x for x,b in (('l',7),('t',8),('r',112)) if q&b)) or '.')
    return ' '.join(o)
import json,math; ZZ=[(k,v['at'],max([80]+[abs(p[0])+20 for r in v.get('road',[]) for p in r])) for k,v in json.load(open(os.environ['PAINT_ZONES']+'/zones.json')).items() if os.path.exists(os.environ['PAINT_ZONES']+'/%s.txt'%k)]
def traced(i,d):
    q=c.P[i][-1 if d==0 else 0]; return next((k for k,a,h in ZZ if math.hypot(q[0]-a[0],q[1]-a[1])<h),'')
rows=[]; C=collections.Counter()
for l in open(TL,encoding='utf-8'):
    i,name,L,same,ng,mt,ps,pt,tf,tb=l.rstrip('\n').split('\t'); i=int(i); L=float(L)
    if same!='same number' or mt==pt: continue
    for d,(n,m0,m1,tg) in enumerate(zip(map(int,ps.split('|')),map(int,mt.split('|')),map(int,pt.split('|')),(tf,tb))):
        if m0==m1 or n==0: continue
        Q=[q for q in merge(i) if q[2]!='J'] if i in T else []; me=''
        if Q:
            z=[w for w in (Q[-1] if d==0 else Q[0])[2].split() if w[0]==('>' if d==0 else '<')]; me=' '.join(z)
        he=''; ok=None
        for a,b,r in BL.get(i,[]):
            if (b>L-45 if d==0 else a<45):
                if d==0: x=(r['turn_lanes_at_end_left'],r['turn_lanes_at_end_right']); he='%s left, %s right%s'%(x[0],x[1],'' if r['sure']=='yes' else ' (not sure)'); ok=x==tuple(map(str,lr(m1,n)))
        src='photo, two readers agree' if ok else 'photo, readers differ' if ok is False else 'photo, one reader' if me else 'drawn on the photo, one reader (place %s)'%traced(i,d) if traced(i,d) else 'older photo reading, one reader'
        C[src.split(' (')[0]]+=1; rows.append((i,name,'a to b' if d==0 else 'b to a',round(L),n,bits(m0,n) if n>1 else '-',bits(m1,n),src,me,he,tag(tg)))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','street','direction','m','lanes','today','new','rests_on','my_reading','second_reader','map_tag')]+rows); print(len(rows),'directions,',len({r[0] for r in rows}),'pieces'); print(C); [print(*r,sep=' | ') for r in rows if 'differ' in r[7]]
