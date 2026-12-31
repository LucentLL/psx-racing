# uc/boxout.py : box sbF back as BUILDER left it (uc/boxin.py)
import pathlib,shutil
B=pathlib.Path('D:/Claude Code/sandboxes/sbF'); K=pathlib.Path('D:/Claude Code/scratch_1224/ground/sbF_before_1231'); n=m=0
assert 'GROUND' in open(B/'AGENT_LOCK.txt').read()
for p in K.rglob('*'):
    if p.is_file() and p.name!='ADDED.txt': shutil.copy2(p,B/p.relative_to(K)); n+=1
for r in open(K/'ADDED.txt').read().split('\n'):
    if r and (B/r).is_file(): (B/r).unlink(); m+=1
print(n,'put back,',m,'of mine taken out')
