# cityrun.py OUTDIR : all main streets by lapcity.py, on paper; the numbers for the whole city: joints that step over 1 ft per direction of travel, lanes that begin with a jump of the curb, approaches with more than five lanes one way, places that fail the program's own rules. No plan file is written
import sys,os,time,collections,json,numpy as np; OUT=sys.argv[1]; sys.argv=['x']; sys.path[:0]=['.']; import lapcity as LC,profile as PF,street as St; os.makedirs(OUT,exist_ok=True); FT=.3048
t0=time.time(); O,c,cut=LC.done if hasattr(LC,'done') else LC.final(); print('laid in %.0f s'%(time.time()-t0),flush=True)
PL,P=LC.final.PL,LC.final.P; mi=lambda L:sum(c.L[i] for i in L)/1609.34
true=lambda r,y:r.true(y) if hasattr(r,'true') and hasattr(r,'wv') else y
def mids(r,g):
    g=int(np.clip(g,2,len(r.g)-3)); o=[]
    for z,x,y in r.band:
        if np.isfinite(x[g]) and abs(x[g]-y[g])>1.2: o.append(r.xy(np.full(len(r.g),(x[g]+y[g])/2),g,g+1)[0])
    N=r.B.N[g]; return sorted(o,key=lambda p:-float(p@N))
END=collections.defaultdict(list); laid=set()   # node -> (arrives | leaves, piece, lanes, direction, left normal, road, station)
for nm,r in O.items():
    F=dict(r.ch)
    for i,a,b in cut[nm]:
        f=F[i]; laid.add(i); e=c.E[i]; na,nb=(e['a'],e['b']) if f else (e['b'],e['a'])
        for n,s,k in((na,a+1,'leaves'),(nb,b-1,'arrives')): g=int(np.clip(round(s),2,len(r.g)-3)); END[n].append((k,i,mids(r,g),r.B.T[g],r.B.N[g],nm,g))
at=collections.defaultdict(list); [(at[e['a']].append(e['i']),at[e['b']].append(e['i'])) for e in c.E]
def today(j,n,out):
    e=c.E[j]
    if len(c.P[j])<2: return None
    atA=e['a']==n; fwd=atA==out
    if e['oneway']:
        if not fwd: return None
        M=LC.mids_today(c,PL,P,j,True,0 if atA else 1)
    else:
        r=PL.r[j]; code=r[0] if r[1]==255 else r[1]; q=(r[3],r[4],1 if (r[5]&15)==2 else 0) if r[2]&8 else {0:(1,1,0),1:(1,1,1),2:(2,2,0),3:(2,2,1),4:(3,3,0),20:(3,3,1)}.get(code)
        if q is None: return None
        X=np.array(P[j],float)[:,:2]; K=St.cum(X); L=K[-1]; m=.05 if atA else L-.05; k=np.array(PL.get(j,L)); S=float(np.interp(m,k[:,0],np.nan_to_num(k[:,3]))); p=St.at(X,[m])[0]; t=np.array(St.tan(X,m)); N=np.array([-t[1],t[0]]); f,b,mm=q; right=S-(f+b+mm)*1.8288
        ys=[right+(v+.5)*3.6576 for v in range(f)] if fwd else [right+(f+mm+v+.5)*3.6576 for v in range(b)]; M=[p+N*y for y in ys]; t=t if fwd else -t; N=N if fwd else -N; return sorted(M,key=lambda z:-float(z@N)),t,N
    if not M: return None
    X=np.array(P[j],float)[:,:2]; L=St.cum(X)[-1]; t=np.array(St.tan(X,.05 if atA else L-.05)); return M,t,np.array([-t[1],t[0]])
J=[]
def comp(A,B,N): 
    a,b=[float(p@N) for p in A],[float(p@N) for p in B]
    if len(a)>len(b): a,b=b,a
    return max(map(abs,min(([y-x for x,y in zip(a,b[k:])] for k in range(len(b)-len(a)+1)),key=lambda v:max(map(abs,v)))))/FT
for n,V in END.items():
    for k,i,M,T,N,nm,g in V:
        if not M: continue
        best=None
        for k2,j,M2,T2,N2,nm2,g2 in V:
            if k=='arrives' and k2=='leaves' and j!=i and M2 and T@T2>.93: v=(c.E[j]['name']==c.E[i]['name'],float(T@T2)); best=(v,j,comp(M,M2,N),'inside',nm2) if best is None or v>best[0] else best
        if best: J.append((round(best[2],1),'inside',i,best[1],n,nm,best[4],len(M))); 
        for j in at[n]:
            if j in laid or j==i: continue
            q=today(j,n,k=='arrives')
            if q is None or T@q[1]<.93: continue
            J.append((round(comp(M,q[0],N),1),'link' if c.E[j]['link'] else 'street as today',i,j,n,nm,c.E[j]['name'] or '-',len(M)))
with open(OUT+'/joints.tsv','w',encoding='utf-8',newline='\n') as f: print('step_ft\tkind\tfrom\tto\tnode\tx\tz\troad\tnext\tlanes',file=f); [print(q[0],*q[1:5],round(float(c.N[q[4]][0])),round(float(c.N[q[4]][1])),*q[5:],sep='\t',file=f) for q in sorted(J,reverse=True)]
for k in('inside','street as today','link'): v=[q[0] for q in J if q[1]==k]; print('joints',k,len(v),'over 1 ft',sum(x>1 for x in v),'over 2 ft',sum(x>2 for x in v),'over 4 ft',sum(x>4 for x in v))
FF=[]; big=[]; beg=[]; full=0
for nm,r in O.items():
    for q in r.check(): j=int(q[0]); FF.append((nm,q[1],j,*(round(float(v)) for v in r.B.M[min(j,len(r.g)-1)])))
    n=len(r.g); full+=n; cnt=np.zeros(n)
    for z,x,y in r.band: cnt+=np.isfinite(x)&(np.abs(np.nan_to_num(x-y))>1.2)
    for a,b,v in PF.runs(list(cnt>5)):
        if v and b-a>8: big.append((nm,a,b,int(cnt[a:b].max()),*(round(float(v)) for v in r.B.M[b-1])))
    y=true(r,r.ER); d=y[:-3]-y[3:]; ok=np.isfinite(d)&(d>1.524)&~r.iJ[:-3]&~r.iJ[3:]; last=-99
    for g in np.flatnonzero(ok):
        if g-last>20: beg.append((nm,int(g),round(float(d[g])/FT,1),*(round(float(v)) for v in r.B.M[g])))
        last=g
for f_,V,h in(('fails',FF,'road\twhat\tstation\tx\tz'),('over5',big,'road\tfrom\tto\tlanes\tx\tz'),('begins',beg,'road\tstation\tjump_ft\tx\tz')):
    with open(OUT+'/%s.tsv'%f_,'w',encoding='utf-8',newline='\n') as f: print(h,file=f); [print(*q,sep='\t',file=f) for q in V]
print('streets',len(LC.STREETS),'laid %.0f mi of street, %.0f mi of roadway per direction'%(mi(laid),full/1609.34),'| own rules fail at',len(FF),'places on',len({q[0] for q in FF}),'roads',collections.Counter(str(q[1]) for q in FF).most_common(6)); print('approaches with more than five lanes one way',len(big),'on',len({q[0] for q in big}),'roads',collections.Counter(q[3] for q in big)); print('lanes that begin with a jump of the curb over 5 ft',len(beg)); print('stopped',LC.STOPPED)
print('two-way streets brought to one middle',len(LC.EVEN),LC.EVEN[:3]); print('mouths at the right filled',len(LC.MOUTHS),'wider than 5 ft',sum(v[4]>5 for v in LC.MOUTHS)); open(OUT+'/mouths.tsv','w').write('road\tpiece\tway\tstation\twidest_ft\tat_node_ft\tmetres\tx\tz\n'+''.join('\t'.join(map(str,v))+'\n' for v in LC.MOUTHS)); why=collections.Counter(); [why.__setitem__(v.split(' (')[0][:34] if not v.startswith('lanes of') else 'under 10 ft',why[v.split(' (')[0][:34] if not v.startswith('lanes of') else 'under 10 ft']+c.L[i]/1609.34) for i,v in LC.STAY.items()]; print('stay as today, miles',{k:round(v,1) for k,v in why.most_common(12)}); print('turn roads',collections.Counter(q[2].split(',')[0] for q in LC.TURNS)); print('halves led',len(LC.SPLITS),'borders eased',len(LC.EASED))
json.dump(dict(turns=LC.TURNS,splits=[list(map(str,q)) for q in LC.SPLITS],eased=[list(map(str,q)) for q in LC.EASED],stay={str(k):v for k,v in LC.STAY.items()},narrow=LC.NARROW),open(OUT+'/lists.json','w')); print('%.0f s'%(time.time()-t0))
