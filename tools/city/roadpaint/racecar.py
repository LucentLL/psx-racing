# racecar.py RACE7.txt WAYS LANEPLAN OUT.tsv : number of lanes the cars have in a lane dump against the race reading, per meter and direction. Only S and S1; the pieces that are missing in the dump are printed first and stay out of the share.
import sys,glob,csv,collections; F,WY,PL,OUT=sys.argv[1:5]; sys.argv=['x']; import streetnum as S,isl
c=S.city(); R=S.load([F]); S.glob.glob=lambda p:[F]; ids=sorted(R); I=set(ids); have={k[0] for t,k,_,P in isl.ways(WY) if t=='L' and k[0] in I}; gone=[i for i in ids if i not in have]
print('%d of %d race pieces are in the dump (%.2f of %.2f km); missing: %s'%(len(have),len(ids),sum(c.L[i] for i in have)/1000,sum(c.L[i] for i in ids)/1000,gone[:30]))
ids=[i for i in ids if i in have]; N=S.mine(c,ids); C=S.cars(c,ids,WY,PL); src=open('linecheck.py').read(); import numpy as np; exec(src[src.index('def lat('):src.index('def lines(')]); DD=dump(WY);
# lanes that are closed lie on their neighbor in a dump without PSX_CITY_PAINTPLAN: a lane counts only when it is 1.6 m and more from the next one counted
def open_(i,ab,s):
    v=sorted(float(np.interp(s,p[:,0],p[:,1])) for p in DD.get((i,ab),[]) if p[0,0]-1<=s<=p[-1,0]+1); n=0; last=-99.
    for x in v:
        if x-last>=1.6: n+=1; last=x
    return n
K=collections.Counter(); D=[]; ST=collections.defaultdict(collections.Counter)
for i in ids:
    w=c.L[i]/len(N[i]); ow=c.E[i]['oneway']; nm=c.E[i]['name']
    for k in (0,1)[:1 if ow else 2]:
        st=[]
        for m,(a,q) in enumerate(zip(N[i],C[i])):
            g=next((r[3] for r in R[i] if r[0]<=m+.5<=r[1]),''); x=a[k]; K['all']+=w
            if x=='X': K['crossing']+=w; st.append(None); continue
            if x is None or g not in('S','S1'): K['open']+=w; st.append(None); continue
            h=min(q[k],open_(i,k==0,min(max(m+.5,min(4.,c.L[i]/2)),max(c.L[i]-4.,c.L[i]/2))))+q[2+k]; n=sum(x); K['judged']+=w; ST[nm]['judged']+=w; ok=h==n; K['right']+=w*ok; ST[nm]['right']+=w*ok
            if not ok: K['too few in the game' if h<n else 'too many in the game']+=w
            st.append(None if ok else (h,n))
        D+=[(i,nm,('with','against')[k],a,b,x[0],x[1]) for a,b,x in S.runs(st) if x]
t=K['all']; print('directions %.2f km: judged %.1f %% | crossing %.1f %% | open %.1f %%'%(t/1000,100*K['judged']/t,100*K['crossing']/t,100*K['open']/t)); print('of the judged length: same number %.1f %% | too few in the game %.1f %% | too many %.1f %%'%tuple(100*K[k]/K['judged'] for k in('right','too few in the game','too many in the game')))
for n,v in sorted(ST.items(),key=lambda z:-(z[1]['judged']-z[1]['right'])): print('  %-34s judged %5.0f m, other number %5.0f m (%.0f %%)'%(n[:34],v['judged'],v['judged']-v['right'],100-100*v['right']/v['judged']))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','street','side','from','to','game','photo')]+D); print(len(D),'stretches, over 15 m:',sum(q[4]-q[3]>15 for q in D))
