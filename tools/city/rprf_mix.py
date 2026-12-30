# rprf_mix.py FILE MEASURED OUT : after streets were moved or added: road heights measured on the NEW lines, taken over where they are better.
# A street file whose lines were changed by hand keeps the old lines' heights (section RPRF), and a new street has none. First
#   node tools/city/rprf_splice.mjs --in FILE --out MEASURED        (measures every road again; the ground raster: PSX_GIS_DIR or tools/city/cache, folder 3dep)
# then this: cluster by cluster of streets that touch, the measured heights are taken only where they bring the streets nearer to the ground by 1 cm rms or a street had none; all else stays byte for byte.
import os,sys,struct,json,numpy as np; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import county_pavement as cp
A,B_,OUT=sys.argv[1:4]
B=os.path.join(os.environ.get('PSX_GIS_DIR') or os.path.join(os.path.dirname(os.path.abspath(__file__)),'cache'),'3dep','box13')
META=json.load(open(B+'.json')); GRID=np.memmap(B+'.f32',dtype='<f4',mode='r',shape=(META['rows'],META['cols'])); LAT0,LON0=35.18456015184093,-80.81770185962013; ML=111132.; MO=111320*np.cos(np.radians(LAT0))
def dem(x,z):
    lon=LON0+np.asarray(x)/MO; lat=LAT0+np.asarray(z)/ML; fc=(lon-META['west'])/META['res_deg']-.5; fr=(META['north']-lat)/META['res_deg']-.5; c=np.floor(fc).astype(int); r=np.floor(fr).astype(int); a=fc-c; b=fr-r
    return (GRID[r,c]*(1-a)+GRID[r,c+1]*a)*(1-b)+(GRID[r+1,c]*(1-a)+GRID[r+1,c+1]*a)*b-97.
def rprf(path):
    b=open(path,'rb').read(); _,_,n=struct.unpack_from('<IiI',b,0); S={struct.unpack_from('<4sii',b,12+12*i)[0]:struct.unpack_from('<4sii',b,12+12*i)[1:] for i in range(n)}; p,_=S[b'RPRF']; c,=struct.unpack_from('<I',b,p); p+=4; R={}
    for _ in range(c):
        e,k,y=struct.unpack_from('<IHh',b,p); p+=8; Y=[y]
        for i in range(k-1):
            d,=struct.unpack_from('<b',b,p); p+=1
            if d==-128: d,=struct.unpack_from('<h',b,p); p+=2
            y+=d; Y.append(y)
        r=b[p]; p+=1; M=np.zeros(k,bool)
        for _ in range(r): u,v=struct.unpack_from('<HH',b,p); p+=4; M[u:v+1]=True
        R[e]=(np.array(Y)/100,M)
    return R
def val(R,E,i):
    e=E[i]; P=np.asarray(e['pts'],float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; Y,M=R[i]; s=np.linspace(0,d[-1],len(Y)); x=np.interp(s,d,P[:,0]); z=np.interp(s,d,P[:,1]); return s,x,z,Y,M,Y-dem(x,z)
def raw(path):
    b=open(path,'rb').read(); n=struct.unpack_from('<IiI',b,0)[2]; S=[struct.unpack_from('<4sii',b,12+12*i) for i in range(n)]; p=next(o for t,o,l in S if t==b'RPRF'); c,=struct.unpack_from('<I',b,p); p+=4; R={}
    for _ in range(c):
        q=p; e,k,y=struct.unpack_from('<IHh',b,p); p+=8
        for i in range(k-1): d=b[p]; p+=1; p+=2*(d==128)
        r=b[p]; p+=1+4*r; R[e]=b[q:p]
    return b,S,R
N,_,E,NE=cp.read_map(A); VA,VB=rprf(A),rprf(B_); bA,SA,XA=raw(A); _,_,XB=raw(B_)
ch=[i for i in range(len(E)) if XA.get(i)!=XB.get(i)]; C=set(ch); seen=set(); take=set(); rep=[]
for i in ch:
    if i in seen: continue
    g=[]; st=[i]; seen.add(i)
    while st:
        j=st.pop(); g.append(j)
        for n in (E[j]['a'],E[j]['b']):
            for k in NE[n]:
                if k in C and k not in seen: seen.add(k); st.append(k)
    f=lambda V:np.concatenate([np.where(v[4],0,v[5]) for v in (val(V,E,j) for j in g if j in VA and j in VB)] or [np.zeros(1)]); a,b=f(VA),f(VB); ra,rb=np.sqrt((a**2).mean()),np.sqrt((b**2).mean()); none=[j for j in g if j not in XA]; t=bool(none) or rb<ra-.01; rep.append((len(g),t,round(float(ra),3),round(float(rb),3),round(float(np.abs(a).max()),2),round(float(np.abs(b).max()),2),len(none),E[g[0]]['name'],N[E[g[0]]['a']].round().tolist()))
    if t: take|=set(g)
# (12-28) A cluster that comes no nearer as a whole can hold streets that do (Moores Chapel Road at its west ring: 21 in off the ground, 11 measured, kept because two others of the cluster lose). They are taken one by one: rms nearer by 1 in, the
# worst place no farther off. Where a street that keeps its old height meets one of them, the new height runs over to the old one within 100 ft (at most half the street).
def enc(e,Y,M):
    q=np.round(np.asarray(Y)*100).astype(int); o=struct.pack('<IHh',e,len(q),q[0])
    for d in np.diff(q): d=int(d); o+=struct.pack('<b',d) if -128<d<128 else struct.pack('<bh',-128,d)
    r=[]; i=0
    while i<len(M):
        if M[i]:
            j=i
            while j+1<len(M) and M[j+1]: j+=1
            r.append((i,j)); i=j
        i+=1
    return o+struct.pack('<B',len(r))+b''.join(struct.pack('<HH',*x) for x in r)
one=set()
for i in ch:
    if i in take or i not in VA or i not in VB: continue
    a,b=val(VA,E,i),val(VB,E,i)
    if (a[4]!=b[4]).any() if len(a[4])==len(b[4]) else (a[4].any() or b[4].any()): continue      # another bridge or tunnel in it: by eye
    f=lambda v:np.where(v[4],0,v[5]); ra,rb=np.sqrt((f(a)**2).mean()),np.sqrt((f(b)**2).mean())
    if rb<ra-.0254 and np.abs(f(b)).max()<=np.abs(f(a)).max()+.01: one.add(i)
X=dict(XA); X.update({j:XB[j] for j in take if j in XB}); new=take|one; print('one by one:',len(one))
for i in sorted(one):
    a,b=val(VA,E,i),val(VB,E,i); s,Y,M=b[0],b[3].copy(),b[4]; L=s[-1]; run=min(30.,L/2)
    for n,d in ((E[i]['a'],s),(E[i]['b'],L-s)):
        if run>0 and any(k not in new and k in XA for k in NE[n] if k!=i): at=0 if d[0]<=d[-1] else -1; u=np.clip(1-d/run,0,1); Y=Y+(a[3][at]-b[3][at])*u*u*(3-2*u)
    X[i]=enc(i,Y,M); print('ONE  %d %s off the ground rms %.1f -> %.1f in'%(i,E[i]['name'],39.37*np.sqrt((np.where(a[4],0,a[5])**2).mean()),39.37*np.sqrt((np.where(M,0,Y-dem(b[1],b[2]))**2).mean())))
sec=struct.pack('<I',len(X))+b''.join(X[e] for e in sorted(X)); out=bytearray(bA[:SA[0][1]]); 
for i,(t,o,l) in enumerate(SA):
    d=sec if t==b'RPRF' else bA[o:o+l]; 
    pad=SA[i][1]-(SA[i-1][1]+SA[i-1][2]) if i else 0; out+=b'\0'*pad; struct.pack_into('<4sii',out,12+12*i,t,len(out),len(d)); out+=d
open(OUT,'wb').write(out); print(len(rep),'clusters,',sum(r[1] for r in rep),'taken,',len(take),'pieces;',len(bA),'->',len(out),'bytes'); rep.sort(key=lambda r:-r[4])
for r in rep[:30]: print('TAKEN' if r[1] else 'kept ',*r[:1],'pieces, off the ground rms %.2f -> %.2f m, worst %.2f -> %.2f, without a profile before %d'%r[2:7],*r[7:])
