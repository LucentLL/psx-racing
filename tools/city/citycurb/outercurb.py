# outercurb.py EXT_TAG LANEPLAN.bytes OUTDIR : the outer curb of every street from the county's survey, with a verdict for every station (4 m). Input cc/raw_TAG_?.npz (ocraw.sh).
#   take = steady for 60 ft and more, our road at most 6 ft wrong in width or its lanes read from a photo; read = steady, but over 6 ft wrong and no lanes read; out:* = no roadway edge
#   out:corner within 40 ft of a crossing or in the corner's curve | out:bay a bump outward of 4 ft and more, under 300 ft long, that comes back on both sides (bus bay, parking bay, driveway) | out:ragged not steady for 60 ft (lots without a curb)
#   out:road another street's line lies between ours and the edge | out:lot over 13 ft farther out than the street's own usual edge | out:none no survey | in = towards the other half of a divided street (MEDIANS)
import os,sys,glob,collections,numpy as np
import cmap as S,shapely,planread; from citytwin import twinside
E,N,NE,deg=S.E,S.N,S.NE,S.deg; tag,plan,OUT=sys.argv[1:4]; PL,_=planread.read(plan)
# the list of stretches read from the photos (READ=file;file): do = apply or today counts as read, stay does not, also not in a piece with a lane set
RD=collections.defaultdict(list)
for f in filter(None,os.environ.get('READ','').split(';')):
    L=open(f,encoding='utf-8').read().split('\n'); h=next(l for l in L if l.startswith('piece\t')).split('\t'); c=[h.index(q) for q in ('piece','do','s0','s1')]; mc=h.index('machine') if 'machine' in h else None
    for l in L:
        q=l.split('\t')
        if q[0].isdigit(): RD[int(q[c[0]])].append(('stay' if mc is not None and len(q)>mc and q[mc].startswith('machine sees') else q[c[1]],float(q[c[2]]),float(q[c[3]])))   # (two readers who disagree: today's road stays)
def isread(i,s):
    if i not in RD: return PL[i][3] is not None
    m=[(0. if a<=s<=b else min(abs(s-a),abs(s-b)),d) for d,a,b in RD[i]]; d,k=min(m); return d<45 and k!='stay'
A=np.concatenate([np.load(f)['arr_0'] for f in sorted(glob.glob('cc/raw_%s_?.npz'%tag))]); A=A[np.lexsort((A[:,1],A[:,0]))]; cut=np.nonzero(np.diff(A[:,0]))[0]+1; RAW={int(a[0,0]):a for a in np.split(A,cut)}
IN={i:twinside(S,E[i]) for i in RAW}
# ---- chains: a street goes on over its nodes (same name, same one-way kind, straightest)
def dirn(e,n,far=15.): p=S.at(e['pts'],e['d'],[0,min(far,e['L'])] if e['a']==n else [e['L'],max(e['L']-far,0)]); u=p[1]-p[0]; return u/(np.hypot(*u)+1e-9)
NX={}
for n in range(len(N)):
    l=[i for i in NE[n] if i in RAW and E[i]['a']!=E[i]['b']]; c=[]
    for x in range(len(l)):
        for y in range(x+1,len(l)):
            a,b=E[l[x]],E[l[y]]
            if a['oneway']!=b['oneway'] or (a['name'] or '')!=(b['name'] or ''): continue
            if a['oneway'] and not ((a['b']==n)!=(b['b']==n)): continue
            k=-float(dirn(a,n)@dirn(b,n))
            if k>.8: c.append((k,l[x],l[y]))
    used=set()
    for k,a,b in sorted(c,reverse=True):
        if a in used or b in used: continue
        used|={a,b}; NX[a,n]=b; NX[b,n]=a
done=set(); CH=[]
for i in sorted(RAW):
    if i in done: continue
    n=E[i]['a']; cur=i; seen={i}
    while (cur,n) in NX and NX[cur,n] not in seen: cur=NX[cur,n]; seen.add(cur); n=E[cur]['a'] if E[cur]['b']==n else E[cur]['b']
    # walk from this end
    c=[]; st=n; 
    while cur is not None and cur not in done:
        fwd=E[cur]['a']==st; done.add(cur); c.append((cur,fwd)); st=E[cur]['b'] if fwd else E[cur]['a']; nx=NX.get((cur,st)); cur=nx if nx is not None and nx not in done else None
    CH.append(c)
res={}   # (piece,side 0 L,1 R) -> dist, verdict
LT=[(i,shapely.LineString(E[i]['pts'])) for i in range(len(E)) if E[i]['L']>1]; 
def between(i,P,Q,skip):
    "another street's line crossed on the way from our line (3 m out) to the edge"
    seg=shapely.linestrings(np.stack([P,Q],1)); a,b=S.ETREE.query(seg,predicate='intersects'); bad=np.zeros(len(P),bool)
    for x,y in zip(a,b):
        if int(y) not in skip: bad[x]=True
    return bad
for c in CH:
    for lr in (0,1):
        s0=0.; Q=[]
        for (i,f) in c:
            r=RAW[i]; e=E[i]; k=lr if f else 1-lr; o=np.arange(len(r)) if f else np.arange(len(r))[::-1]; na,nb=(e['a'],e['b']); ds=np.minimum(np.where(deg[na]>2,r[:,1],1e9),np.where(deg[nb]>2,e['L']-r[:,1],1e9))
            pv=(r[:,2] if k==0 else r[:,3]); d=r[:,4+k]; sg=1 if k==0 else -1; P=r[:,6:8]; NL=r[:,8:10]*sg; inn=IN[i]==('LR'[k])
            ok=~np.isnan(d); bad=np.zeros(len(r),bool)
            if ok.any(): bad[ok]=between(i,P[ok]+NL[ok]*2.2,P[ok]+NL[ok]*np.maximum(d[ok],2.3)[:,None],set(NE[na])|set(NE[nb])|{i})
            for q in o: Q.append((s0+(r[q,1] if f else e['L']-r[q,1]),i,k,q,d[q],pv[q],ds[q],inn,bad[q]))
            s0+=e['L']
        if not Q: continue
        t=np.array([x[0] for x in Q]); d=np.array([x[4] for x in Q],float); ds=np.array([x[6] for x in Q]); inn=np.array([x[7] for x in Q]); bad=np.array([x[8] for x in Q]); v=np.array(['?']*len(Q),dtype=object)
        v[np.isnan(d)]='out:none'; v[bad]='out:road'; v[(ds<12)&(v=='?')]='out:corner'; v[inn]='in'; use=v=='?'
        # single wild stations: median of three among neighbours
        dm=d.copy(); ix=np.nonzero(use)[0]
        for j,q in enumerate(ix):
            w=[ix[z] for z in (j-1,j,j+1) if 0<=z<len(ix) and abs(t[ix[z]]-t[q])<9]; dm[q]=np.median(d[w])
        # steady segments: no more than 1 ft in 13 ft from station to station; a crossing in between does not break the level
        seg=[]; cur=[]
        for q in ix:
            if cur and (t[q]-t[cur[-1]]>9 or abs(dm[q]-dm[cur[-1]])>.32): seg.append(cur); cur=[]
            cur.append(q)
        if cur: seg.append(cur)
        # pieces of the same level right after a gap at a crossing count as one length
        ln=[t[g[-1]]-t[g[0]]+4 for g in seg]; lv=[np.median(dm[g]) for g in seg]; tot=list(ln)
        for z in range(len(seg)):
            for y in (z-1,z+1):
                if 0<=y<len(seg) and abs(lv[y]-lv[z])<.6 and abs(t[seg[max(y,z)][0]]-t[seg[min(y,z)][-1]])<60: tot[z]+=ln[y]
        for z,g in enumerate(seg):
            g=np.array(g)
            if tot[z]<18: v[g]='out:ragged'; continue
            m=(np.abs(t-t[g].mean())<max(200,ln[z]))&use; L0=np.median(dm[m]); dev=lv[z]-L0
            left=[lv[y] for y in range(max(0,z-3),z) if ln[y]>=8 and t[g[0]]-t[seg[y][-1]]<40]; right=[lv[y] for y in range(z+1,min(len(seg),z+4)) if ln[y]>=8 and t[seg[y][0]]-t[g[-1]]<40]
            if ln[z]<92 and left and right and lv[z]-min(left)>1.2 and lv[z]-min(right)>1.2: v[g]='out:bay'; continue
            if dev>4. and tot[z]<150: v[g]='out:lot'; continue
            v[g]='ok'
        for q,x in enumerate(Q): res[x[1],x[2],x[3]]=(dm[q],v[q])
# ---- width: over 6 ft wrong and no lanes read -> read
W=open(OUT+'/outer_curb.tsv','w',encoding='utf-8'); W.write('piece\tside\ts\tsurvey_m\tstatus\tbuilt_m\n'); FT=collections.Counter(); ROW=[]
for i,r in RAW.items():
    n=len(r); D=np.full((2,n),np.nan); V=[[res.get((i,k,q),(np.nan,'out:none')) for q in range(n)] for k in (0,1)]
    for k in (0,1): D[k]=[x[0] if x[1]=='ok' else np.nan for x in V[k]]
    off=np.stack([r[:,2]-D[0],r[:,3]-D[1]]); wrong=np.nansum(off,0)
    for k in (0,1):
        for q in range(n):
            d,st=V[k][q]
            if st=='ok': st='take' if abs(wrong[q])<=1.83 or isread(i,r[q,1]) else 'read'
            W.write('%d\t%s\t%.1f\t%s\t%s\t%.2f\n'%(i,'LR'[k],r[q,1],'' if np.isnan(d) else '%.2f'%d,st,r[q,2+k])); FT[st]+=4/.3048
            ROW.append((i,k,r[q,1],d,st,r[q,2+k],r[q,6]+r[q,8]*(d if k==0 else -d),r[q,7]+r[q,9]*(d if k==0 else -d)))
W.close(); np.save('cc/oc_%s.npy'%tag,np.array([(a,b,c,d,f,g,h) for a,b,c,d,e,f,g,h in ROW])); open('cc/oc_%s.txt'%tag,'w').write('\n'.join(x[4] for x in ROW))
tot=sum(v for k,v in FT.items() if k!='in')
for k,v in FT.most_common(): print('%-12s %9.0f ft  %6.1f miles  %4.1f %%'%(k,v,v/5280,100*v/tot))
