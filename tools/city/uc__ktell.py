# uc/_ktell.py LOG "n1117 e16417-e632" [nth] : the points of one side as station, y : width
import sys,re; sys.path[:0]=['uc','.']; import ow
L=[l for l in open(sys.argv[1],encoding='utf-8',errors='replace') if 'KrTell] '+sys.argv[2] in l]; print(len(L),'lines')
for l in (L if len(sys.argv)<4 else [L[int(sys.argv[3])]]):
    P=re.findall(r'(-?[\d.]+),(-?[\d.]+):([\d.]+)',l.split('| points')[1]); print(' '.join('%d,%.1f:%s'%(*ow.sy([(float(a),float(b))])[0],c) for a,b,c in P))
