# phcov.py : for the ten places the finest photo on file (cm a pixel) on a 60 m grid 100 m round the junction
import mos,csv,os,numpy as np
IX=[(f,x,z,m,p) for f,x,z,m,p in mos.J.IX if os.path.exists(f)]
for l in list(csv.reader(open('C:/Users/mcgee/PSXWork/batch1/'+(os.environ.get('LIST') or 'LIST.tsv')),delimiter='\t'))[1:]:
    x,z=float(l[2]),float(l[3]); print(l[0],l[1])
    for dz in (100,50,0,-50,-100): print('   ',' '.join('%5s'%(lambda r:'-' if not r else '%.1f'%min(r))([100*m/p for f,a,b,m,p in IX if max(abs(a-x-dx),abs(b-z-dz))<m/2-3]) for dx in (-100,-50,0,50,100)))
