# fillbase.py : one row per place of the line tables with everything we know there WITHOUT the line reading: curb (survey), median edge or yellow line, number of lanes, kind of place. Writes tmp/fill_base.pkl
import sys,csv,collections,pickle,glob,os,math
CTL='C:/Users/mcgee/PSXWork/medians145/cs/out/lp57_f9.bytes'; src=open('photolines.py',encoding='utf-8').read(); src=src[:src.index('\nfor i in ids:\n')]
TB=[('nine','tmp/pl9_all.tsv'),('eastway','C:/Users/mcgee/PSXWork/batch1/from_lanes/eastway_lines_photo3.tsv'),('race','tmp/race_lines_d.tsv')]
RW=[(g,r) for g,f in TB for r in csv.DictReader(open(f,encoding='utf-8'),delimiter='\t')]; I=sorted({int(r['edge']) for _,r in RW})
os.environ['NGAME']='C:/Users/mcgee/PSXWork/lanes145/sim/s36g/ways.txt'; sys.argv=['x',CTL,','.join(map(str,I)),'x']; exec(compile(src,'photolines','exec'))
RAW=S.load(sorted(glob.glob('rd10/*.txt')))
def raw(i,s):   # what stands in the reading there: own signs, other roadway's signs
    ow=c.E[i]['oneway']
    for a,b,x,g,f,nt in sorted(RAW[i],key=lambda r:(r[4]!='third',r[4]!='ownr',r[3]=='U')):
        if '?' in x or x=='J': continue
        if a-.6<=s<=b+.6 or (b>c.L[i]-1.5 and s>=a): return (x.split('##')[0].split() if ow else x.replace('##',' ## ').split()),g,nt
    return [],'',''
nb=c.S[b'NODE']; fl=lambda n:nb[4+9*n+8]; AT=collections.defaultdict(list)
for e in c.E: AT[c.ab[e['i']][0]].append(e['i']); AT[c.ab[e['i']][1]].append(e['i'])
def head(i,d):   # direction of travel at the far end, end node
    L=c.L[i]; return (tan(c.P[i],L),c.ab[i][1]) if d else (-tan(c.P[i],0),c.ab[i][0])
def start(i,d): return tan(c.P[i],0) if d else -tan(c.P[i],c.L[i])
def nxt(i,d):   # the piece the street goes on in
    t,n=head(i,d); b=None
    for j in AT[n]:
        if j==i or c.E[j]['link'] or c.E[j]['name']!=c.E[i]['name']: continue
        f=c.ab[j][0]==n
        if c.E[j]['oneway'] and not f: continue
        k=float(start(j,f)@t)
        if k>.75 and (b is None or k>b[0]): b=(k,j,f)
    return b[1:] if b else None
def crossing(n,nm,link=False): return any((c.E[j]['link'] if link else c.E[j]['name']!=nm and not c.E[j]['link']) for j in AT[n])
def ahead(i,d,s):   # way to the next signal or crossing node, and to the next link node, both ways
    nm=c.E[i]['name']; L=c.L[i]; x=L-s if d else s; j,f=i,d; sg=ex=None; h=0
    while x<300 and h<12:
        n=c.ab[j][1] if f else c.ab[j][0]
        if sg is None and fl(n)&4: sg=x
        if ex is None and crossing(n,nm,True): ex=x
        k=nxt(j,f)
        if k is None: break
        j,f=k; x+=c.L[j]; h+=1
    return sg,ex
def exbehind(i,d,s): n=c.ab[i][0] if d else c.ab[i][1]; return (s if d else c.L[i]-s) if crossing(n,c.E[i]['name'],True) else None
def turn60(i,s): L=c.L[i]; a=np.unwrap([np.arctan2(*tan(c.P[i],z)[::-1]) for z in np.arange(max(0,s-30),min(L,s+30)+.1,3.)]); return float(np.degrees(a.max()-a.min()))
# chains: position along the street
CH={}; pv=collections.defaultdict(list); DI=[(i,d) for i in range(len(c.E)) if (c.E[i]['name'] in {c.E[j]['name'] for j in I}) and not c.E[i]['link'] for d in((True,) if c.E[i]['oneway'] else(True,False))]
N={k:nxt(*k) for k in DI}
for k,v in N.items():
    if v: pv[v].append(k)
cid=0
for k in sorted(DI,key=lambda k:(len(pv[k])>0,k)):
    if k in CH: continue
    x=0; j=k; 
    while j and j not in CH: CH[j]=(cid,x); x+=c.L[j[0]]; j=N.get(j)
    cid+=1
O=[]; EC={}; PLT={i:pl.get(i,c.L[i]) for i in I}
for g,r in RW:
    i=int(r['edge']); s0=float(r['s_from_a_m']); d=r['direction']=='ab'; ow=bool(c.E[i]['oneway']); L=c.L[i]
    if (i,s0) not in EC:
        T=PLT[i]; ok=~np.isnan(T[:,1])&~np.isnan(T[:,2]); hard=ok.sum()>1; B=borders(i,s0,T,ok,hard,ow); tw=twin(i,s0) if ow else None
        rr=A[i][min(len(A[i])-1,int(s0/L*len(A[i])))]; pi=tuple(float(np.interp(s0,T[ok,0],np.abs(T[ok,1+z]))) if hard else None for z in(0,1)); EC[i,s0]=(B,tw,rr,raw(i,s0),turn60(i,s0),pi)
    B,tw,rr,(tk,gr,nt),t6,pi=EC[i,s0]; le,ri=(B[0],B[1]) if B else (None,None); n=rr[0] if d else rr[1]
    if ow and le is not None and tw and le>tw/2+1.8*(sum(n) if n and n!='X' else 2): le=None
    sg,ex=ahead(i,d,s0); eb=exbehind(i,d,s0); ch,x0=CH.get((i,d),(-i,0)); xx=x0+(s0 if d else L-s0)
    O.append(dict(g=g,i=i,s=s0,d=d,ow=ow,street=c.E[i]['name'],sure=r['sure']=='1',why=r.get('why_not','') or '',lines=[float(z) for z in r['lines_between_lanes_m'].split()] if r['lines_between_lanes_m'][:1] in'+-' and len(r['lines_between_lanes_m'])>1 else [],yel=float(r['yellow_m']) if r['yellow_m'] not in('-','') else None,le=le,ri=ri,n=n,nother=rr[1] if d else rr[0],tok=tk,grade=gr,nf=r.get('number_from') or 'read',ef=r.get('edges_from',''),turn=t6,sig=sg,ex=ex,exb=eb,ch=ch,x=xx,L=L,twin=tw,planedge=pi))
pickle.dump(O,open('tmp/fill_base.pkl','wb')); K=collections.Counter((o['g'],o['sure'],o['n'] not in(None,'X'),o['ow'],o['le'] is not None,o['ri'] is not None) for o in O)
for k,v in sorted(K.items(),key=str): print(v,'%s sure=%s number=%s oneway=%s left=%s right=%s'%k)
