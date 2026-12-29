# holds.py : which pieces wait. A stretch of 20 m and more counts when the machine agrees or the fresh reader (sure) gave the same number; else the piece keeps today's lanes. -> tmp/hold.json, tmp/one.json
import sys,csv,json,collections,os,io,contextlib
ST=[]
for T,K in(('tmp/blind_table1.tsv','tmp/blind_key.tsv'),('tmp/blind_table2.tsv','tmp/blind_key2.tsv'),('tmp/blind_table3.tsv','tmp/blind_key3.tsv'),('tmp/blind_table4.tsv','tmp/blind_key4.tsv'),('tmp/blind_table5.tsv','tmp/blind_key5.tsv')):
    if not os.path.exists(T): continue
    sys.argv=['x',T,K]
    with contextlib.redirect_stdout(io.StringIO()): exec(open('blind2.py').read())
    ST+=[(r['i'],r['a'],r['b'],r['his'],r['who'],r['kd'],r['no']) for r in res]
def settled(i,a,b,x):
    n=sum(z.startswith('>') for z in x.split())
    return any(s[0]==i and min(s[2],b)-max(s[1],a)>.5*min(b-a,s[2]-s[1]) and s[3]==n and s[4] in('LANES','machine') for s in ST)
if __name__=='__main__':
    print(collections.Counter((s[5],s[4]) for s in ST))
    sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
    two=collections.defaultdict(list)
    for r in csv.reader(open('tmp/two10b.tsv',encoding='utf-8'),delimiter='\t'): two[int(r[1])].append((int(r[3]),int(r[4]),r[0],r[5]))
    hold={}; one={}
    for i in R:
        L=cum(c.P[i])[-1]; bad=[]; alone=0; good=0; un=0
        for a,b,x,g,n,f in merge(i):
            if x=='J': continue
            if '?' in x: un+=b-a; continue
            a_,b_=round(a),round(b); v=[t for t in two[i] if t[0]==a_ and t[1]==b_]; s=settled(i,a_,b_,x)
            if (v and v[0][2]=='agree') or s: good+=b-a
            elif v and b-a>=20: bad.append((a_,b_,x))
            elif not v and b-a>=8: alone+=b-a
        if un>max(45,.3*L): hold[i]='not read on %d of %d m'%(un,L)
        elif bad: hold[i]='readers differ '+' '.join('%d-%d'%t[:2] for t in bad)
        elif alone and not good: one[i]=round(alone)
    json.dump({str(k):v for k,v in hold.items()},open('tmp/hold_all.json','w')); json.dump({str(k):v for k,v in one.items()},open('tmp/one_all.json','w'))
    json.dump(sorted(set(hold)|set(one)),open('tmp/hold.json','w')); print('hold',len(hold),'one reader',len(one),sum(one.values()),'m')
    by=collections.Counter(c.E[i]['name'] for i in hold); print(by.most_common(30)); print({k:v for k,v in hold.items() if 'not read' in v})
