# own reading against other-half reading of the same stretch
import csv,collections
R=collections.defaultdict(list)
for r in csv.reader(open('rd10_all.tsv',encoding='utf-8'),delimiter='\t'): R[int(r[0])].append((float(r[1]),float(r[2]),r[3],r[4],r[5],r[6]))
def cnt(x):
    t=x.split(); return (sum(z=='>l' for z in t),sum(z in('>','>tl','>tr') for z in t),sum(z=='>r' for z in t))
same=dif=0; o=[]
for i,v in R.items():
    A=[x for x in v if ':' not in x[5]]; B=[x for x in v if ':' in x[5]]
    for a in A:
        for b in B:
            x,y=max(a[0],b[0])+4,min(a[1],b[1])-4
            if y-x<6 or 'J' in(a[2],b[2]) or '?' in a[2] or '<' in a[2] : continue
            if cnt(a[2])==cnt(b[2]): same+=y-x
            else: dif+=y-x; o.append((round(y-x),i,round(x),round(y),a[2],a[3],b[2],b[3],a[5],b[5]))
print('same %.1f km, different %.1f km'%(same/1000,dif/1000))
for q in sorted(o,reverse=True)[:60]: print(*q,sep='\t')
