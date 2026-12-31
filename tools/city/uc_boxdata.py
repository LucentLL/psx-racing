# uc/boxdata.py x DATA : only the data files of DATA into box sbF, on top of uc/boxin.py (the originals stay in KEEP, uc/boxout.py puts all back)
import sys,subprocess,os,shutil,pathlib,filecmp
B=pathlib.Path('D:/Claude Code/sandboxes/sbF'); K=pathlib.Path('D:/Claude Code/scratch_1224/ground/sbF_before_1231'); W='D:/Claude Code/wt/ground'; TR,D=sys.argv[1],pathlib.Path(sys.argv[2])
assert 'GROUND' in open(B/'AGENT_LOCK.txt').read(); K.mkdir(exist_ok=True); g=lambda *a:subprocess.run(['git','-c','safe.directory=*','-C',W,*a],capture_output=True,check=True).stdout
new=set(open(K/'ADDED.txt').read().split('\n')) if (K/'ADDED.txt').exists() else set(); n=m=0
def put(rel,src=None,data=None):
    global n,m
    t=B/rel; k=K/rel
    if t.exists():
        old=t.read_bytes(); d=data if data is not None else open(src,'rb').read()
        if old==d or (rel.endswith('.cs') and old.replace(b'\r\n',b'\n').lstrip(b'\xef\xbb\xbf')==d.replace(b'\r\n',b'\n').lstrip(b'\xef\xbb\xbf')): return
        if not k.exists() and rel not in new: k.parent.mkdir(parents=True,exist_ok=True); shutil.copy2(t,k)
        n+=1
    else: new.add(rel); d=data if data is not None else open(src,'rb').read(); m+=1
    t.parent.mkdir(parents=True,exist_ok=True); t.write_bytes(d)
for sub in('Assets/PSXRacing/Resources','CityPlan'):
    for p in (D/sub).rglob('*'):
        if p.is_file(): put(str(p.relative_to(D)).replace('\\','/'),src=p)
open(K/'ADDED.txt','w').write('\n'.join(sorted(x for x in new if x))); print(n,'replaced (kept),',m,'new')
