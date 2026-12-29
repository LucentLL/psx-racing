# bt4.py TABLE KEY : blind reader against my readings (rd10_all), both directions; machine's number of lines beside it
import sys,csv,re,collections; T,K=sys.argv[1:3]; sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
two=collections.defaultdict(list)
for r in csv.reader(open('tmp/two10b.tsv',encoding='utf-8'),delimiter='\t'): two[int(r[1])].append((int(r[3]),int(r[4]),r[0],int(r[6]),r[7]))
k={r[0]:r for r in csv.reader(open(K),delimiter='\t')}; C=collections.Counter(); out=[]
num=lambda v:int(re.match(r'\d+',v).group(0)) if re.match(r'\d+',v or '') else None
for r in csv.DictReader(open(T,encoding='utf-8'),delimiter='\t'):
    no=r['stretch']; _,i,a,b,kd=k[no]; i=int(i); a=float(a); b=float(b)
    mm=[(min(b,q)-max(a,p),x,n,f) for p,q,x,g,n,f in merge(i) if min(b,q)-max(a,p)>1 and x!='J']; x=max(mm)[1] if mm else '-'; t=x.split(); w=sum(z.startswith('>') for z in t); g=sum(z.startswith('<') for z in t); oneway=c.E[i]['oneway']
    hw,hg=num(r['lanes_with_arrow']),num(r['lanes_against_arrow']); m=[z for z in two[i] if min(z[1],b)-max(z[0],a)>.5*(b-a)]
    sure=r['sure'].strip().lower()=='yes'; same=hw==w and (oneway or hg==g); mach=bool(m) and hw-1<=m[0][3]<=hw+1
    v='same' if same and sure else 'machine' if sure and mach else 'none' if sure else 'not sure'; C[kd,v]+=1; C[kd,v,'m']+=round(b-a)
    out.append((no,i,c.E[i]['name'],round(a),round(b),kd,v,x,hw,hg if not oneway else '',r['middle'][:22],m[0][3] if m else '',r['remark'].strip()))
if __name__=='__main__':
    print(dict(C))
    for z in out:
        if z[6]!='same': print(*z[:10],sep='|',end=' '); print('['+z[10]+'] lines',z[11],'|',z[12][:230])
