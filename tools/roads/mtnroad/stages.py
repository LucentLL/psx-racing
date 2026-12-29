import json,os
from lib import *
ART={}
for d in os.listdir(R+'Assets/PSXRacing/Art'):
    p=R+'Assets/PSXRacing/Art/'+d
    if os.path.isdir(p):
        for f in os.listdir(p):
            if f.endswith('_side.json'): ART[f[:-10]]=d
for k in list(ART): ART[k+'r']=ART[k]
def sidefile(pre,kind): f=W+f'rev/{pre}_{kind}.json'; return f if os.path.exists(f) else R+f'Assets/PSXRacing/Art/{ART[pre]}/{pre}_{kind}.json'
if __name__=='__main__':
    for pre,d in ART.items():
        if pre.endswith('r') and pre[:-1] in ART: continue
        st=Stage(pre); s=json.load(open(R+f'Assets/PSXRacing/Art/{d}/{pre}_side.json')); print(pre,d,'length',round(float(st.s[-1])),'roads',len(s['roads']),'km',round(sum(r['lenM'] for r in s['roads'])/1000,1),'gone',s.get('gone'),{c:sum(r['cls']==c for r in s['roads']) for c in sorted({r['cls'] for r in s['roads']})},'cont',[i for i,r in enumerate(s['roads']) if r['cont']])
