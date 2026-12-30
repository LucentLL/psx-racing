# nine.py : the nine other streets of the plan: tmp/pl9_*.tsv (photolines.py) against today's game (s36g). Per street two rows of numbers, base = whole roadway / all sure places. Writes tmp/nine_a.tsv, tmp/nine_b.tsv, tmp/pl9_all.tsv
import sys,csv,collections,glob,re,subprocess,math; sys.argv=['x']; import os,numpy as np,streetnum as S; from street import tan
c=S.city()
def bend(i,x):   # how far the map line turns within 7 m either side, degrees
    L=c.L[i]; a=np.unwrap([math.atan2(*tan(c.P[i],min(L,max(0,z)))[::-1]) for z in np.arange(max(0,x-7),min(L,x+7)+.1,2.)]); return math.degrees(a.max()-a.min())
NM=['Providence Road','South Tryon Street','Albemarle Road','University City Boulevard','Wilkinson Boulevard','Brookshire Boulevard','North Tryon Street','Sharon Road','Park Road']
if len(os.environ.get('ONLY',''))>1: NM=os.environ['ONLY'].split(';')
LOG=open('tmp/nine.log',encoding='utf-8').read() if os.path.exists('tmp/nine.log') else ''; ALL=[]; H=None; B=[]; TT=collections.Counter(); WW={}; WA=[]
W='C:/Users/mcgee/PSXWork/lanes145/sim/s36g/ways.txt'
print('%-26s %7s | %5s %6s %6s %6s %6s | %s'%('street','km','sure','of it*','unsure','noline','number?','min'))
for n in NM:
    f='tmp/pl9_%s.tsv'%n.replace(' ','')
    if not os.path.exists(f): print('%-26s not there yet'%n); continue
    m=(list(re.finditer(re.escape(n[:28])+r' \| (\d+) m of roadway \| sure (\d+) % \(of it (\d+) %.*?not sure (\d+) % \| no line.*?(\d+) % \| yellow.*?(\d+) % \| number.*?(\d+) % \| ([\d.]+) min of one processor, ([\d.]+)',LOG)) or [None])[-1]; v=m.groups() if m else ('0',)*9
    print('%-26s %7.1f | %4s%% %5s%% %5s%% %5s%% %5s%% | %s (clock %s), yellow missing %s%%'%(n,int(v[0])/1000,v[1],v[2],v[3],v[4],v[6],v[7],v[8],v[5]))
    T=list(csv.reader(open(f,encoding='utf-8'),delimiter='\t')); H=T[0]; nb=0; sr=sum(r[5]=='1' for r in T[1:])
    for r in T[1:]:
        if r[5]=='1' and bend(int(r[0]),float(r[1]))>6: r[5]='0'; r[10]='bend'; nb+=1
    if nb: csv.writer(open(f,'w',newline='',encoding='utf-8'),delimiter='\t').writerows(T); open('tmp/nine_bend.txt','a').write('%s\t%d\t%d\n'%(n,nb,sr))
    ALL+=T[1:]
    if not os.path.exists(f[:-4]+'_lk.tsv') or os.path.getmtime(f[:-4]+'_lk.tsv')<os.path.getmtime(f): subprocess.run(['py','-3','linecheck.py',W,f,f[:-4]+'_lk.tsv','0'],stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL)
    nf={(r[0],float(r[1]),r[6]):r[8] for r in T[1:]}; K=collections.Counter(); WD=[]
    for r in csv.DictReader(open(f[:-4]+'_lk.tsv',encoding='utf-8'),delimiter='\t'):
        g=nf[r['edge'],float(r['s']),r['direction']]; d=float(r['largest_m']); q='other' if d>90 else 'a' if d<=.3 else 'b' if d<=.6 else 'c' if d<=1.2 else 'd'; K[g,q]+=1; TT[g,q]+=1
        if q!='other':   # the same row with its sideways offset taken out, and the width of the inner lanes
            a=sorted(map(float,r['photo'].split())); b=sorted(map(float,r['dump'].split())); e=np.subtract(b,a); e=np.abs(e-(e.max()+e.min())/2).max(); mm=len(a)>1; K[g,'shift']+=mm and e<=.3; TT[g,'shift']+=mm and e<=.3; K[g,'two']+=mm; TT[g,'two']+=mm
            if len(a)>1: WD.append((np.mean(np.diff(a)),np.mean(np.diff(b))))
    B.append((n,K)); WW[n]=np.median(WD,0) if WD else (0,0); WA.extend(WD)
if H: csv.writer(open('tmp/pl9_all.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([H]+ALL)
print("\ntoday's game against the painted lines; number read by me | in brackets: places with the game's own number, not read by anybody")
def row(n,K):
    o='%-26s'%n
    for g in('read','game'):
        N=sum(K[g,q] for q in('a','b','c','d','other')); D=N-K[g,'other']; o+=' | %4d places: other number %3.0f%%, of the rest within 0.6 m %3.0f%%, over 1.2 m %3.0f%%, right but for one sideways shift %3.0f%%'%(N,100*K[g,'other']/max(N,1),100*(K[g,'a']+K[g,'b'])/max(D,1),100*K[g,'d']/max(D,1),100*K[g,'shift']/max(K[g,'two'],1))
    w=WW.get(n); print(o+('' if w is None else ' | lane width photo %.2f game %.2f m'%tuple(w)))
WW['all']=np.median(WA,0)
for n,K in B: row(n,K)
row('all',TT)
