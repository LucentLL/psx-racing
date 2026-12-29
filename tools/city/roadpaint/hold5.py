# hold5.py : pieces where a NEW lane set would be built although a stretch of it has only my reading. A piece is free when every stretch whose number is not today's is counted the same by the fixed machine number or a fresh reader, and nothing on it is contradicted
# -> tmp/hold.json (all pieces that wait), tmp/ask.tsv (stretches for the fresh reader: piece s0 s1 my reading, why, street, metres)
import sys,json,csv,collections
exec(open('holds2.py').read().split("\nif __name__=='__main__':")[0])
T={int(r[0]):r for r in csv.reader(open('tmp/sett12.tsv',encoding='utf-8'),delimiter='\t') if r and r[0].isdigit()}
W={}; ask=[]; free=0; km=collections.Counter()
MM={i:M[i] for i in M}
for i,r in T.items():
    if r[5]!='apply': continue
    L=float(r[2]); now=int(r[3] or 0); two=not c.E[i]['oneway']; bad=[]
    for a,b,x,g,n,f in merge(i):
        if x=='J' or b-a<12: continue
        w=sum(z.startswith('>') for z in x.split()); ag=sum(z.startswith('<') for z in x.split()); tot=w+ag+(1 if 'C' in x.split() else 0)
        ov=[z for z in BL[i] if min(z[1],b)-max(z[0],a)>.5*min(b-a,z[1]-z[0]) and z[4]]; ok=any(z[2]==w and (not two or z[3] is None or z[3]==ag) for z in ov)
        m=[z for z in M[i] if min(z[1],b)-max(z[0],a)>.6*(b-a)]; k=m[0][2] if m else 'nobody'
        s='two' if ok or k=='fits, number fixed' else 'against' if k in('too few','too many') and b-a>=14 else 'unread' if '?' in x or g=='U' else 'weak'
        km[(s,'new' if tot!=now else 'as today')]+=b-a
        if s=='unread' or (s in('weak','against') and tot!=now): bad.append((round(a),round(b),x,s+' '+k,b-a))
    if bad: W[i]='; '.join('%d-%d %s %s'%t[:4] for t in bad); ask+=[(i,t[0],t[1],t[2],t[3],r[1],round(t[4])) for t in bad]
    else: free+=1
for i,h in hold.items():
    if h.startswith('not read'): W.setdefault(i,h)
if __name__=='__main__':
    json.dump({str(k):v for k,v in W.items()},open('tmp/hold.json','w')); csv.writer(open('tmp/ask.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows(ask)
    print('pieces with a new set',sum(r[5]=='apply' for r in T.values()),'free',free,'wait',len(ask) and len({q[0] for q in ask})); print({' / '.join(k):round(v/1000,1) for k,v in km.items()})
    z=collections.Counter(); n=collections.Counter()
    for q in ask: z[q[5]]+=q[6]; n[q[5]]+=1
    print([(s,n[s],v) for s,v in z.most_common()]); print('stretches',len(ask),'m',sum(q[6] for q in ask))
