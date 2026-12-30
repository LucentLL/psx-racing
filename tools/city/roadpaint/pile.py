# pile.py : which stretches of the nine streets nobody has read (number of lanes), and those with one more stripe beside a read number. Writes tmp/pile_need.tsv (piece, street, from, to, why, one-way)
import sys,csv,collections; sys.argv=['x']; import streetnum as S; c=S.city()
NM=['Providence Road','South Tryon Street','Albemarle Road','University City Boulevard','Wilkinson Boulevard','Brookshire Boulevard','North Tryon Street','Sharon Road','Park Road']
E=[e for e in c.E if e['name'] in NM and not e['link']]; A=S.mine(c,[e['i'] for e in E]); B=collections.defaultdict(list)
for r in list(csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_lanes/number_maybe_short_nine.tsv',encoding='utf-8'),delimiter='\t')): B[int(r['edge'])].append(float(r['s_from_a_m']))
def join(v,g):
    o=[]
    for a,b in sorted(v):
        if o and a<=o[-1][1]+g: o[-1][1]=max(b,o[-1][1])
        else: o.append([a,b])
    return o
R=[]; K=collections.Counter()
for e in E:
    i=e['i']; L=c.L[i]; v=A[i]; w=L/len(v); un=[(m*w,(m+1)*w) for m,z in enumerate(v) if z[0] is None or (z[0]!='X' and not e['oneway'] and z[1] is None)]; u=sum(b-a for a,b in un); K['road']+=L; K['unread']+=u; K['roadway unread']+=u*(1 if e['oneway'] else 2)
    for why,q in(('short?',[(s-6,s+6) for s in B.get(i,())]),('unread',un if u>3 else [])):
        for a,b in join(q,25):
            a,b=max(0,a-12),min(L,b+12)
            if a<30: a=0
            if L-b<30: b=L
            R.append([i,e['name'],round(a,1),round(b,1),why,int(e['oneway'])]); K[why]+=b-a; K[why+' n']+=1
# a short? stretch that lies inside an unread one is dropped
U=[r for r in R if r[4]=='unread']; R=[r for r in R if r[4]=='unread' or not any(u[0]==r[0] and u[2]<=r[2] and u[3]>=r[3] for u in U)]
csv.writer(open('tmp/pile_need.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','street','from','to','why','oneway')]+R)
print({k:round(v) for k,v in K.items()}); N=collections.Counter()
for r in R: N[r[4],'one-way' if r[5] else 'two-way']+=(r[3]-r[2])/1000; N[r[4],'pieces']+=1
print({k:round(v,1) for k,v in N.items()}); S2=collections.Counter()
for r in R: S2[r[1]]+=(r[3]-r[2])/1000
print({k:round(v,1) for k,v in S2.items()}); print('widest halves', sorted(((e['width'],e['i']) for e in E if e['oneway']),reverse=True)[:6])
