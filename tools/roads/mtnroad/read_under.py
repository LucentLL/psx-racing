import re,sys
f=sys.argv[1]; head=None; rows=[]
for l in open(f,encoding='utf-8'):
    if l.startswith('  P '):
        s=[(m[0].strip(),float(m[1])) for m in re.findall(r'([^;:]+?) (-?\d+\.\d+)(?=;)',l.split(': ',1)[1])]; rows.append((head,l.split(':')[0].strip(),[x for x in s if not re.search('Forest|Crown|Grass|StandIn|Fern|Shrub|Card|Tree|Bush|Weed|Boulder',x[0])]))
    else: head=l.split()
print(len(rows),'points; with nothing drawn at all:',sum(1 for r in rows if not r[2]))
deep=[]; same=0
for h,p,s in rows:
    if h[0]=='slit': print(h,p,s[:4]); continue
    if h[0]!='edge' or not s: continue
    y=float(h[3]); t=s[0][1]; d=(y-t)/.0254
    if d>1: deep.append((int(h[1]),float(h[2]),round(d,1),s[0][0],p))
    else: same+=1
print('1 in outside the pavement, where the file has nothing beside it: level or higher %d, lower by more than 1 in %d'%(same,len(deep)))
import itertools
deep.sort()
g=[]
for r in deep:
    if g and abs(r[0]-g[-1][-1][0])<=8 and abs(r[1]-g[-1][-1][1])<6: g[-1].append(r)
    else: g.append([r])
for q in g: print('  %d to %d m, %.1f to %.1f m across: %d points, lower by %.1f to %.1f in, there: %s, e.g. %s'%(q[0][0],q[-1][0],min(r[1] for r in q),max(r[1] for r in q),len(q),min(r[2] for r in q),max(r[2] for r in q),sorted({r[3] for r in q}),q[len(q)//2][4]))
