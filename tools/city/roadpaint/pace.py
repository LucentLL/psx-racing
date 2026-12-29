# pace.py PLACE STEP start|end [note] : line in batch1/PACE.tsv
import sys,time; P='C:/Users/mcgee/PSXWork/batch1/PACE.tsv'; pl,st,w=sys.argv[1:4]; n=' '.join(sys.argv[4:]); t=time.strftime('%H:%M'); L=open(P).read().rstrip('\n').split('\n')
if w=='start': L.append('\t'.join([pl,'LANES',st,t,'',n]))
else:
    for i in range(len(L)-1,-1,-1):
        c=L[i].split('\t')
        if len(c)>3 and c[0]==pl and c[1]=='LANES' and c[2]==st and (len(c)<5 or not c[4]): c=(c+['','',''])[:6]; c[4]=t if w=='end' else w; c[5]=n or c[5]; L[i]='\t'.join(c); break
open(P,'w').write('\n'.join(L)+'\n')
