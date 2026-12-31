# uc/altrees.py LIST.tsv.. OUT.bytes : the trees read off the photo (s, y, crown m, kind) into CityPlan/charlotte_treepoints.bytes ("TPNT" v1)
import os,sys,struct; os.environ['OWEND']='4300'; sys.path[:0]=['uc','.']; import ow
R=[tuple(map(float,l.split('\t')[:4])) for f in sys.argv[1:-1] for l in open(f) if l.strip() and l[0]!='#']; P=ow.xy([r[:2] for r in R])
open(sys.argv[-1],'wb').write(b'TPNT'+struct.pack('<ii',1,len(R))+b''.join(struct.pack('<ffBB',*p,round(r[2]*10),int(r[3])) for p,r in zip(P,R))); print(len(R),'trees')
