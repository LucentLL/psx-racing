# dfix.py FILE LINE k:delta .. : moves single dashes of a dashed line along it (m)
import sys,re; f,n,*A=sys.argv[1:]; T=open(f,encoding='utf-8').read().split('\n'); n=int(n); l=T[n]; m=re.search(r'dashes=([\d.:,\-]+)',l); D=[list(map(float,x.split(':'))) for x in m[1].split(',')]
for a in A: k,d=a.split(':'); D[int(k)]=[D[int(k)][0]+float(d),D[int(k)][1]+float(d)]
T[n]=l[:m.start(1)]+','.join('%.2f:%.2f'%tuple(q) for q in D)+l[m.end(1):]; open(f,'w',encoding='utf-8').write('\n'.join(T)); print(T[n][:260])
