from stagelist import *
from collections import Counter
r=rows(); SEV={'merges wrong':60,'same road twice':50,'does not exist':45,'missing':40,'wrong shape':35,'wrong width':30,'wrong surface':15,'not decided':5,'right':0}
def w(x):
    pre,a,b,sd,nm,ph,g,v=x
    if v.startswith('CURED') or v=='gate place': return 1e6-a/1e4
    if v=='wrong width' and nm=='the race road': return (100+(b-a)/50)*(RACES[pre]+1)
    return SEV[v]*(RACES[pre]+1)+(b-a)/1000
r.sort(key=lambda x:(-w(x),list(NAME).index(x[0]),x[1]))
o=['MOUNTAIN AND LAKE STAGES: EVERY SIDE ROAD AND EVERY STRETCH THAT IS WRONG, WORST FIRST (MTNROADS, 12-26)',
'Looked at on NC OneMap photos with the game\'s lines laid over them (shift photo to map measured on five stages). Widths read by eye, +-0.5 m. "right" = position and kind agree as far as the photo shows it; under trees that is weaker, and mouths were not measured. "missing" is not complete: on Valley Boulevard two more mouths turned up only at the third look.',
'Nine stages have files (Blowing Rock, Gillespie Gap, Little Switzerland, Blue Ridge Parkway, Mount Mitchell, Switzerland NC 226A, Beech Gap, Chimney Rock, Lake Lure); a tenth was not found in the repository. Races = entries in events, clubs and ladder that use the stage.','',
'ORDER I PROPOSE (races first, then how wrong it is, then what one trace covers)',
'1. Gillespie Gap, the climb, 3,310 to 5,265 m: 19 races; three lanes instead of two for two kilometres, with the truck lanes, the runaway bed and the side mouths. Read on paper: GAP_READING.txt.',
'2. Blowing Rock, Main Street, 6,200 to 7,300 m: 20 races; curb, sidewalk, the signalled junction at 6,848 m and four parking lots.',
'3. Blowing Rock, the five mouths at the Parkway, 4,100 to 4,270 m: 20 races; one trace.',
'4. Gillespie Gap, the junction at the start, 0 to 130 m, and 5,550 to 5,650 m: 19 races; the first thing he sees in 19 races, but small.',
'5. Little Switzerland: 17 races; the two roads under the Parkway bridges, the parking lot, the drive on the wrong side.',
'6. Blue Ridge Parkway (overlooks, the link to US 221) and Mount Mitchell (lots, the start triangle): 9 races each.',
'7. NC 226A, Chimney Rock, Beech Gap, Lake Lure: 0 to 3 races each.',
'8. The roads that do not exist (four) can go out in any build: they only have to be left out.','',
'races | stage | metres | side | name | photo says | game has | verdict']
for pre,a,b,sd,nm,ph,g,v in r:
    o.append(f"{RACES[pre]} | {NAME[pre]} | {a:,}"+(f" to {b:,}" if b!=a else '')+f" | {sd or 'whole road'} | {nm} | {ph} | {g} | {v}")
o+=['','COUNT']+[f"{NAME[p]} ({RACES[p]} races): "+', '.join(f'{n} {k}' for k,n in Counter(x[7] for x in r if x[0]==p).most_common()) for p in NAME]
open('LIST.txt','w',encoding='utf-8').write('\n'.join(o)+'\n'); print(len(o)); print('\n'.join(o[5:60])[:7000]); print('\n'.join(o[-10:]))
