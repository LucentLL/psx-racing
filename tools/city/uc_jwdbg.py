# uc/jwdbg.py OUTDIR n1+n2+.. : rows and pavement of one crossing, drawn on the photo, also when it is refused
import sys; sys.path[:0]=[r'C:\Users\mcgee\PSXWork\ground\j145']
import out as O, solve as S, numpy as np
from PIL import Image,ImageDraw
n=tuple(int(y) for y in sys.argv[2].split('+')); r=S.solve(n[0],set(n)); print('why',r['why'],'arms',len(r.get('arms',[]))); r.get('rows') or sys.exit()
for q in r['rows']: print(q['piece'],'a' if q['fromA'] else 'b','s %.1f'%q['se'],'L',np.round(q['L'],1),'R',np.round(q['R'],1),'widths %.1f %.1f'%(q['dl'],q['dr']),q['in'],'back',q['back'])
g,w=O.ring_of(r); print('ring',w,None if g is None else len(g['ring']))
print({k:(type(v).__name__,(getattr(v,'geom_type','') or (len(v) if hasattr(v,'__len__') else v))) for k,v in r.items()})
