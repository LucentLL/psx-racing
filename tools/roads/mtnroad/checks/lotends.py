# lotends.py <wide.json> <out.json> : a short drive ends in a lot or a yard, not in the hill: its end is a real end (meet 1), it does not fade under the ground over its last 14 to 22 m
import sys,json
d=json.load(open(sys.argv[1])); n=0
for r in d['roads']:
    if r.get('cont')==3 and not r.get('meet') and r.get('st2',-1)<0 and r['lenM']<100: r['meet']=1; n+=1
json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False); print('ends made real:',n,'of',len(d['roads']))
