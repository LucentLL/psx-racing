# fillsheet.py MODE N SEED OUTPREFIX : tables for plsee.py. MODE odd = sure places the fill misses by over 1.2 m (red ticks = reading); fill = N not-sure places the final rule reaches; both = N where equal widths and the unsure reading agree (0.3 m) and the rule does not reach
import sys,random,csv; MODE,N,SEED,OUT=sys.argv[1:5]; GRP=sys.argv[5] if len(sys.argv)>5 else 'nine,eastway'; sys.argv=['x',GRP]; exec(open('fillgen.py',encoding='utf-8').read().split("if __name__=='__main__':")[0])
fm=lambda o,p:' '.join('%+.2f'%v for v in sorted((o['curb']+x if o['d'] else o['curb']-x for x in p),reverse=True)); R=[]
def rd(o): return o['T'] if o.get('T') and len(o['T'])==o['N']-1 else None
if MODE=='odd':
    for o in SU:
        p,w=F(o,30,250)
        if p is not None and dev(o,p)>1.2: R.append((o,p,w))
else:
    for o in NS:
        p,w=F(o,0,250); a=A(o,'A1')
        if MODE=='fill' and p is not None: R.append((o,p,w))
        if MODE=='fillread' and p is not None and rd(o) and dev(o,p)<=.3: R.append((o,(np.array(p)+np.array(rd(o)))/2,w))
        if MODE=='both' and p is None and a is not None and rd(o) and dev(o,a)<=.3: R.append((o,(np.array(a)+np.array(rd(o)))/2,'A1 and reading'))
    M=len(R); random.Random(int(SEED)).shuffle(R); R=R[:int(N)]; print('drawn %d of %d places'%(len(R),M))
csv.writer(open(OUT+'.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('edge','s_from_a_m','lines_between_lanes_m','yellow_m','of_these_solid_m','sure','direction','strength_of_weakest')]+[(o['i'],o['s'],fm(o,p),'-','-','1','ab' if o['d'] else 'ba',0) for o,p,w in R])
csv.writer(open(OUT+'_ck.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('edge','s','direction','dump')]+[(o['i'],o['s'],'ab' if o['d'] else 'ba',fm(o,o['T']) if o.get('T') else 'no') for o,p,w in R])
open(OUT+'.where','w').write(' '.join('%d:%s'%(o['i'],o['s']) for o,p,w in R))
for j,(o,p,w) in enumerate(R): print(j+1,o['street'][:16],o['i'],o['s'],'ab' if o['d'] else 'ba',' '.join(o['tok']),'|',w,'|',o['why'],'| reading off by %.2f'%dev(o,p) if rd(o) else '| no reading',o['k'])
