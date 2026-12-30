import sys,json,csv; sys.argv=['x']
from street import *
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes')
H={int(l.split('\t')[0]) for l in open('C:/Users/mcgee/PSXWork/batch1/from_lanes/held_ten.tsv') if l[:1].isdigit()}
W={int(z) for z in json.load(open('tmp/hold.json'))}|{int(z) for z in json.load(open('tmp/hold_joint.json'))}; Q={int(l.split('\t')[0]) for l in open('tmp/ask.tsv') if l[:1].isdigit()}
S={int(r['piece']):r for r in csv.DictReader(open('tmp/sett12.tsv',encoding='utf-8'),delimiter='\t')} if 'piece' in open('tmp/sett12.tsv').readline() else {}
E=[i for i,e in enumerate(c.E) if e['name']=='Eastway Drive' and not e['link']]; print(len(H),'held at MEDIANS; Eastway among them',[i for i in E if i in H]); print('Eastway waiting now',[i for i in E if i in W or i in Q]); print('sett12 header',open('tmp/sett12.tsv').readline()[:200])
