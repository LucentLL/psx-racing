# uc/boxtiles.py TILES OUT x0,x1,z0,z1 : a folder an editor box reads as a build's CityTiles (PSX_FL_SHIPPED): today's tiles as copies, mine over them, the list file written anew
import sys,os,shutil,pathlib
A=pathlib.Path('C:/Users/mcgee/PSXWork/tiles144f'); M=pathlib.Path(sys.argv[1]); O=pathlib.Path(sys.argv[2]); x0,x1,z0,z1=map(int,sys.argv[3].split(','))
assert O.parent==M.parent and O.name.startswith('box') and M!=O; O.mkdir(exist_ok=True); head=[l for l in open(A/'manifest.txt').read().splitlines() if l.startswith('#') or '=' in l]; rows=[]; mine=0
for x in range(x0,x1+1):
    for z in range(z0,z1+1):
        n=f't{x}_{z}.bin'; s=M/n if (M/n).exists() else A/n
        if not s.exists(): continue
        mine+=s.parent==M; shutil.copyfile(s,O/n); rows.append((z,x,os.path.getsize(O/n)))
rows.sort(); head=[('tiles=%d'%len(rows)) if l.startswith('tiles=') else ('note=test view, %d tiles of %s over today\'s'%(mine,M.name) if l.startswith('note=') else ('cover=part' if l.startswith('cover=') else l)) for l in head]
open(O/'manifest.txt','w',newline='\n').write('\n'.join(head+['%d,%d,%d'%(x,z,b) for z,x,b in rows])+'\n'); print(len(rows),'tiles,',mine,'mine')
