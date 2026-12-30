# dumpin.ways(path) : a dump of car lines in either form. MEDIANS' ways_TAG.tsv holds only the list, the points lie in ways_TAG.bin: it is turned into a text file here first (w2t.py). Handing the .tsv to linecheck.py or eyechk.py directly gave "no lanes" for every piece (his ew3, 12-29).
import re,os,subprocess
def ways(p):
    q=p.replace('\\','/'); m=re.search(r'ways_(\w+)\.(tsv|bin)$',q)
    if not m: return p
    t=os.path.join(os.path.dirname(os.path.abspath(__file__)),'tmp/w_%s.txt'%m[1]); b=q[:-3]+'bin'
    if not os.path.exists(t) or os.path.getmtime(t)<os.path.getmtime(b) or os.path.getsize(t)<1e6:
        r=subprocess.run(['py','-3','w2t.py',m[1],t,'cars_tenall.txt'],cwd=os.path.dirname(os.path.abspath(__file__)),stdin=subprocess.DEVNULL,capture_output=True,text=True); print('turned into',t,r.stdout.strip()[-60:],r.stderr[-200:])
        if r.returncode: raise SystemExit('STOP: the dump could not be read')
    return t
