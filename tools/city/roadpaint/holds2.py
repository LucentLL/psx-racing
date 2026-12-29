# holds2.py : which pieces wait, strict (12-29 09:30). A stretch is settled where the machine's number is FIXED by island, lines and curb (two12.py) and equals mine, or where a fresh reader (sure) counted the same; weak = the machine's range only holds my number
# -> tmp/hold.json (wait), tmp/weak.tsv (stretches), tmp/status.json {piece: [m fixed, m blind, m weak, m against, m nobody]}
import sys,csv,json,collections,os,re
sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
BL=collections.defaultdict(list); BD={}
for T,K in(('tmp/blind_table%s.tsv'%n,'tmp/blind_key%s.tsv'%('' if n==1 else n)) for n in range(1,10)):
    if not(os.path.exists(T) and os.path.exists(K)): continue
    k={r[0]:r for r in csv.reader(open(K),delimiter='\t')}
    for r in csv.DictReader(open(T,encoding='utf-8'),delimiter='\t'):
        v=re.match(r'\d+',r['lanes_with_arrow'] or ''); g=re.match(r'\d+',r['lanes_against_arrow'] or '')
        if v and k[r['stretch']][0:1] and not(r['stretch']=='25' and '5' not in K): _,i,a,b,kd=k[r['stretch']]; BL[int(i)].append((float(a),float(b),int(v.group(0)),int(g.group(0)) if g else None,r['sure'].strip().lower()=='yes',r['stretch']))
for r in csv.reader(open('tmp/blind_more.tsv',encoding='utf-8'),delimiter='\t'): BL[int(r[0])].append((float(r[1]),float(r[2]),int(r[3]),None,True,'part'))   # where his remark names the place a lane is fully open, or only the oncoming side was cut off
M=collections.defaultdict(list)
for r in csv.reader(open('tmp/two12.tsv',encoding='utf-8'),delimiter='\t'): M[int(r[1])].append((int(r[3]),int(r[4]),r[0],r[6],r[7]))
hold={}; weak=[]; st={}; blind_against=[]
for i in R:
    L=cum(c.P[i])[-1]; q=[0,0,0,0,0]; bad=[]; un=0
    for a,b,x,g,n,f in merge(i):
        if x=='J' or b-a<1: continue
        if '?' in x or g=='U': un+=b-a; continue
        w=sum(z.startswith('>') for z in x.split()); ag=sum(z.startswith('<') for z in x.split()); ov=[z for z in BL[i] if min(z[1],b)-max(z[0],a)>.5*min(b-a,z[1]-z[0]) and z[4]]
        ok=[z for z in ov if z[2]==w and (c.E[i]['oneway'] or z[3] is None or z[3]==ag)]; no=[z for z in ov if z not in ok]
        m=[z for z in M[i] if min(z[1],b)-max(z[0],a)>.6*(b-a)]; k=m[0][2] if m else ''
        if ok: q[1]+=b-a
        elif k=='fits, number fixed': q[0]+=b-a
        elif no and f!='third' and f!='ownr': q[3]+=b-a; bad.append((round(a),round(b),x,'blind %d'%no[0][2])); blind_against.append((i,round(a),round(b),x,no[0][2],no[0][5]))
        elif k in('too few','too many') and b-a>=14: q[3]+=b-a; bad.append((round(a),round(b),x,'machine %s-%s'%m[0][3:5]))
        elif m: q[2]+=b-a; weak.append((i,round(a),round(b),x,k,f))
        else: q[4]+=b-a; weak.append((i,round(a),round(b),x,'nobody',f))
    st[i]=[round(z) for z in q]+[round(un)]
    if un>max(45,.3*L): hold[i]='not read on %d of %d m'%(un,L)
    elif bad: hold[i]='against '+' '.join('%d-%d %s (%s)'%t for t in bad)
if __name__=='__main__':
    json.dump({str(k):v for k,v in hold.items()},open('tmp/hold_strict.json','w')); json.dump({str(k):v for k,v in st.items()},open('tmp/status.json','w'))
    csv.writer(open('tmp/weak.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows(weak)
    t=[sum(v[j] for v in st.values())/1000 for j in range(6)]; print('km: machine fixed %.1f, fresh reader %.1f, weak %.1f, against %.1f, nobody %.1f, not read %.1f'%tuple(t)); print('pieces against',len(hold)); print('blind against my count:'); [print(*z) for z in blind_against]
