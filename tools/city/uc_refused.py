# uc/refused.py BAKELOG OWN.json[,OWN2.json] : own traced surfaces the bake did not lay (must be 0): refused, or solved on another map
import re,sys,json
L=open(sys.argv[1],encoding='utf-8',errors='replace').read(); own=set()
for f in sys.argv[2].split(','): own|=set(json.load(open(f)))
bad=[]
for m in re.finditer(r'n(\d+)[:]? ([^\n;|]{5,160})',L):
    if int(m[1]) in own and re.search(r"not on its outline|solved on another map|refus|not laid|crosses itself",m[0]): bad.append((int(m[1]),m[2][:90]))
bad=sorted(set(bad)); print(len(own),'own surfaces,',len({b[0] for b in bad}),'not laid',bad); m=re.search(r'[^\n]*laid[^\n]*refused[^\n]*',L); print(m[0][:260] if m else 'no summary line'); sh=re.search(r'next junction.s on a short edge\] (\d+)',L); print('dropped because two rows meet on a short street:',sh[1] if sh else 0); sys.exit(1 if bad or sh else 0)
