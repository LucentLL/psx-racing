# uc/missingcheck.py ORDER.tsv WITNESS.tsv OUT.tsv : the ordered list with a verdict per place. lay = the county survey AND the state's road table have a street there (or a photo, looked at by hand); out = no side street; look = only one witness, nobody has looked yet
import sys,csv,re,collections
O=list(csv.DictReader(open(sys.argv[1],encoding='utf-8'),delimiter='\t')); W={r['order']:r for r in csv.DictReader(open(sys.argv[2],encoding='utf-8'),delimiter='\t')}
OUT_={'49':'nothing there on the photo, not in the state table','60':'field on the photo, not in the state table','307':'drive of a parking lot beside the crossing','310':'old alley 19 ft wide beside a fence, no leg of the signal','433':'court for people on foot, 13 ft'}
SEEN={'290':'on the photo','316':'on the photo','349':'on the photo','355':'on the photo, narrow'}
fw=re.compile(r'^(I-\d+|SR \d+|US \d+)( ramp)?$|ramp',re.I); C=collections.Counter(); H=list(O[0])+['verdict','why','name','state_lanes']
for r in O:
    w=W[r['order']]; r['name']=w['name_in_state'] or r['name_in_survey']; r['state_lanes']=w['state_lanes']
    if r['order'] in OUT_: v,y='out',OUT_[r['order']]
    elif r['order'] in SEEN: v,y='lay',SEEN[r['order']]
    elif fw.search(r['name_in_survey']) and 'Service' not in r['name_in_survey']: v,y='out','freeway or ramp, no side street'
    elif w['state']!='no': v,y='lay','survey and state table'
    else: v,y='look','survey only'
    r['verdict'],r['why']=v,y; C[r['group'],v]+=1
open(sys.argv[3],'w',encoding='utf-8').write('\t'.join(H)+'\n'+''.join('\t'.join(str(r[h]) for h in H)+'\n' for r in O))
for g in'123': print('group',g,{v:C[g,v] for v in('lay','look','out')})
