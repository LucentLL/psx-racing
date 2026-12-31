# uc/jointcheck.py DATA_TODAY TAG_TODAY DATA_NEW TAG_NEW PIECES OUT.tsv : every joint between two pieces of the redone streets, and every end where they meet a street of today, with the sideways jump in feet, new beside today
# TAG = dumps of the game's own program (extrun.sh): ext_TAG.bin pavement edges, lane_TAG.bin outer edges of the lanes, every 4 m. PIECES = a curb file or a list of piece numbers. A joint counts where two pieces run on straight (cos > .8), at crossings too (lanes only there)
# what: lanes (outer lines) | pavement (edge, only where no other street joins). kind: inside = both pieces redone, END = one of them is as today. Limit 1 ft.
import sys,collections,numpy as np; sys.path[:0]=['uc','.']; import streetfile as F; from streetfile import at
D0,T0,D1,T1,PF,OUT=sys.argv[1:7]; dt=np.dtype([('i','<i4'),('s','<f4'),('l','<f4'),('r','<f4')])
def TK():
    import todaycity as TC; k=TC.city(); k.L=lambda i:float(F.cum(k.P[i])[-1]); return k
def dump(f):
    X=np.fromfile(f,dt); c=np.nonzero(np.diff(X['i']))[0]+1; return {int(a['i'][0]):a for a in np.split(X,c)}
PS={int(l.split('\t')[0]) for l in open(PF,encoding='utf-8').read().split('\n') if l.split('\t')[0].isdigit()}
def joints(D,tag,PS):
    k=F.Kit(D) if D!="today" else TK(); X=dump('ext_%s.bin'%tag); Y=dump('lane_%s.bin'%tag); n=collections.defaultdict(list); R={}
    for i,e in enumerate(k.E):
        for q in set(e[:2]): n[q].append(i)
    def end(i,q):
        P=np.asarray(k.P[i],float); L=k.L(i); st=k.E[i][0]==q; p=P[0] if st else P[-1]; u=(at(P,min(6,L))-p) if st else (p-at(P,max(L-6,0))); u=u/(np.hypot(*u)+1e-9); nl=np.array([-u[1],u[0]]); o={}
        for nm,Z in(('pavement',X),('lanes',Y)):
            if i in Z and len(Z[i]): z=Z[i][0 if st else -1]; o[nm]=(p+nl*float(z['l']),p-nl*float(z['r']))
        return p,(u if st else -u),o     # u = away from the joint
    for q,l in n.items():
        if not any(i in PS for i in l): continue
        V={i:end(i,q) for i in l if k.E[i][0]!=k.E[i][1]}; c=sorted(((-float(V[a][1]@V[b][1]),a,b) for a in V for b in V if a<b and (a in PS or b in PS) and k.E[a][4]==k.E[b][4]),reverse=True); used=set()
        for co,a,b in c:
            if co<.8 or a in used or b in used: continue
            used|={a,b}; u=V[b][1]-V[a][1]; u=u/(np.hypot(*u)+1e-9); nl=np.array([-u[1],u[0]])
            fa=k.E[a][1]==q; fb=k.E[b][0]==q     # does the piece run in the direction a -> b
            for nm in('lanes','pavement'):
                if nm=='pavement' and len(l)>2 or nm not in V[a][2] or nm not in V[b][2]: continue
                A=V[a][2][nm] if fa else V[a][2][nm][::-1]; B=V[b][2][nm] if fb else V[b][2][nm][::-1]
                for z,sd in enumerate(('left','right')): R[q,a,b,nm,sd]=(float((B[z]-A[z])@nl)*3.28084,k.names[k.E[a][2]] or k.names[k.E[b][2]],V[a][0],len(l),'inside' if a in PS and b in PS else 'END')
    return R
A,B=joints(D0,T0,PS),joints(D1,T1,PS); O=[]
for K in sorted(set(A)|set(B)): a,b=A.get(K),B.get(K); r=b or a; O.append((K,r,a and a[0],b and b[0]))
note=lambda K,r,b: 'a whole lane more or less at a crossing: turn lane, or a lost lane?' if b is not None and K[3]=='lanes' and r[3]>2 and min(abs(abs(b)-w*m) for w in(10,11,12) for m in(1,2))<1 else ''
O.sort(key=lambda o:-abs(o[3] or 0)); f=lambda v:'' if v is None else '%+.1f'%v
open(OUT,'w',encoding='utf-8').write('crossing\tpiece_a\tpiece_b\twhat\tside\tkind\tstreets_at_it\tjump_today_ft\tjump_new_ft\tx\tz\tname\tnote\n'+''.join('%d\t%d\t%d\t%s\t%s\t%s\t%d\t%s\t%s\t%.0f\t%.0f\t%s\t%s\n'%(*K,r[4],r[3],f(a),f(b),*r[2],r[1],note(K,r,b)) for K,r,a,b in O))
for nm in('lanes','pavement'):
    for kd in('inside','END'): z=[o for o in O if o[0][3]==nm and o[1][4]==kd]; J=[o for o in z if abs(o[3] or 0)>1]; print(nm,kd,len(z),'values; over 1 ft: today',sum(abs(o[2] or 0)>1 for o in z),'new',sum(abs(o[3] or 0)>1 for o in z),'of which a whole lane at a crossing',sum(bool(note(o[0],o[1],o[3])) for o in J),'| largest new %.1f ft'%max([abs(o[3] or 0) for o in z] or [0]))
