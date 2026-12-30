# citysum.py OUT.tsv LIST.tsv part.tsv .. : sums of citycurb.py by kind, and the list of the runs of 60 ft and more that are over 6 ft off
import sys,glob,collections,numpy as np,os,json
R=[]; 
for f in sys.argv[2:]:
    for l in open(f,encoding='utf-8').read().split('\n')[1:]:
        q=l.split('\t')
        if len(q)>10: R.append((int(q[0]),q[1],int(q[2]),q[3],q[4],float(q[5]),float(q[6]),float(q[7]),float(q[8]),float(q[9]),float(q[10]),q[11] if len(q)>11 else ''))
MI=4/1609.344; T=collections.defaultdict(list)
for r in R: T[r[3]].append(r[10]/.3048); T[r[3]+' cls %d'%r[2]].append(r[10]/.3048)
print('%-22s %8s %7s %7s %7s | %7s %7s %7s | %7s'%('kind','miles','<=1 ft','<=2 ft','<=3 ft','2-6 ft','6-12 ft','>12 ft','median'))
for k in sorted(T):
    a=np.array(T[k]); b=np.abs(a); print('%-22s %8.0f %6.0f%% %6.0f%% %6.0f%% | %6.0f%% %6.0f%% %6.0f%% | %+7.1f   narrower>2 %2.0f%%, wider>2 %2.0f%%'%(k,len(a)*MI,(b<=1).mean()*100,(b<=2).mean()*100,(b<=3).mean()*100,((b>2)&(b<=6)).mean()*100,((b>6)&(b<=12)).mean()*100,(b>12).mean()*100,np.median(a),(a<-2).mean()*100,(a>2).mean()*100))
S=collections.defaultdict(list)
for r in R: S[r[0],r[4]].append(r)
O=[]
for (i,sd),l in S.items():
    l.sort(key=lambda r:r[5]); run=[]
    for r in l+[None]:
        if run and (r is None or abs(r[10])<=1.83 or r[5]-run[-1][5]>9 or (r[10]>0)!=(run[-1][10]>0)):
            L=run[-1][5]-run[0][5]+4
            if L>=18: m=run[len(run)//2]; O.append((L,i,m[1],m[2],m[3],sd,run[0][5],run[-1][5],np.median([x[10] for x in run])/.3048,m[6],m[7]))
            run=[]
        if r is not None and abs(r[10])>1.83: run.append(r)
O.sort(key=lambda r:-r[0]); open(sys.argv[1],'w',encoding='utf-8').write('m\tpiece\tname\tcls\tkind\tside\ts0\ts1\toff_ft\tx\tz\n'+''.join('%.0f\t%d\t%s\t%d\t%s\t%s\t%.0f\t%.0f\t%+.1f\t%.0f\t%.0f\n'%o for o in O)); print(len(O),'runs over 6 ft for 60 ft and more, %.0f miles'%(sum(o[0] for o in O)/1609.344))
