import sys; sys.path[:0]=['.']
import lap7,numpy as np; O,c,cut=lap7.final(); sys.stdout.reconfigure(line_buffering=True)
for q in lap7.final.note: print(q)
for nm,r in O.items(): print(nm,'L %.0f'%r.L,'bw',r.bw,'dev %.2f'%r.dev,'kinks',r.kink,'no street',r.none,'fit %.2f/%.2f'%tuple(np.percentile(np.abs(r.res),(50,90))),[str(z) for z in r.slots if z.kind!='T' or r.name.startswith('Link')]); F=r.check(); print('   check',len(F),F[:6],r.notes)
