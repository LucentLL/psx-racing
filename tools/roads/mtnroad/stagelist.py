# step 2: the list of all stages (looked at on NC OneMap photos; widths read by eye, +-0.5 m)
import json
from stages import *
NAME=dict(brock='Blowing Rock',gap='Gillespie Gap',swiss='Little Switzerland',brp='Blue Ridge Parkway',mtm='Mount Mitchell',swa='Switzerland NC 226A',beech='Beech Gap',chimney='Chimney Rock',lure='Lake Lure')
RACES=dict(brock=20,gap=19,swiss=17,brp=9,mtm=9,swa=3,beech=2,chimney=2,lure=0)
# side roads the photo contradicts: (station, side) -> verdict, photo says, game has (None = as in the file)
S={'gap':{(829,'L'):('wrong shape','church parking lot, about 25 x 40 m of asphalt','a 4.2 m lane in a loop'),
 (4454,'L'):('wrong shape','gravel lay-by beside the road, 8 to 10 m wide','a 3.2 m gravel lane'),(5292,'L'):('wrong shape','gravel lay-by beside the road, 8 to 10 m wide','a 3.2 m gravel lane'),
 (1105,'R'):('wrong shape','a paved drive that leaves the other way',None),(3109,'R'):('does not exist','nothing visible, woods',None),(5929,'L'):('does not exist','nothing visible, woods',None),
 (804,'L'):('wrong surface','gravel','paved, 5.2 m'),(1643,'L'):('wrong surface','gravel','paved, 5.2 m'),
 (0,'L'):('merges wrong','one junction with a left-turn lane, a right-turn channel and a paved triangle','two plain mouths 42 m apart'),(42,'L'):('merges wrong','the second leg of the same junction (see 0 m)',None)},
'brock':{(6848,'R'):('merges wrong','signalled junction: turn lanes, crosswalks, an island','a plain mouth, 7.0 m'),
 (4102,'R'):('merges wrong','flared mouth with an island','a plain mouth, 6.1 m'),(4202,'R'):('merges wrong','flared mouth','a plain mouth, 6.1 m'),(4202,'L'):('merges wrong','flared mouth','a plain mouth, 4.2 m'),(4258,'R'):('merges wrong','flared mouth with an island','a plain mouth, 7.0 m'),(4270,'L'):('merges wrong','flared mouth','a plain mouth, 5.2 m'),
 (5918,'L'):('wrong shape','drive to a parking lot about 100 m long (5,790 to 5,890 m)','the drive alone, 4.2 m, no lot'),(6003,'L'):('wrong shape','a parking area','a 3.4 m lane'),(7056,'L'):('wrong shape','a parking lot at a building','a 3.4 m lane'),(7189,'R'):('wrong shape','a parking lot','a 3.4 m lane'),(7234,'R'):('wrong shape','a parking lot','a 4.2 m lane'),
 **{k:('gate place','see the sheet',None) for k in [(7927,'L'),(7936,'R'),(7954,'R'),(8142,'R'),(8274,'R'),(8395,'L'),(8418,'L'),(8464,'R'),(8891,'L'),(9408,'L')]}},
'swiss':{(5020,'R'):('does not exist','woods; the gravel drive is on the left side','a 3.4 m gravel lane on the right'),(5728,'R'):('wrong shape','the lane lies about 10 m further on and 5 m to the right',None),
 (6865,'R'):('not decided','nothing visible, trees over it',None),(6588,'R'):('not decided','nothing visible, trees over it',None),(7102,'R'):('wrong shape','the parking lot of a building','a 4.2 m lane'),(4911,'R'):('not decided','several legs under trees',None)},
'brp':{(360,'L'):('wrong width','overlook 8 to 9 m wide behind an island','a 3.4 m lane'),(978,'L'):('wrong width','overlook 8 to 9 m wide behind an island','a 3.4 m lane'),(1122,'L'):('wrong width','overlook 8 to 9 m wide behind an island','a 3.4 m lane'),
 (1274,'R'):('wrong shape','overlook 8 to 9 m wide behind an island','a 3.4 m lane that lies on the island'),(2289,'R'):('wrong width','overlook 8 to 9 m wide behind an island','a 3.4 m lane'),(4240,'L'):('wrong width','overlook 8 to 9 m wide behind an island','a 3.4 m lane'),
 (5799,'L'):('wrong width','overlook 8 to 9 m wide behind an island','a 3.4 m lane'),(6841,'L'):('wrong width','parking lot about 14 m wide','a 3.4 m lane'),(5177,'L'):('wrong width','about 5 m','3.4 m'),
 (6537,'R'):('merges wrong','the link to US 221 meets in two legs round a grass triangle','one one-way leg, about 2 m beside the real one')},
'mtm':{(3793,'R'):('wrong shape','a parking lot along the road, about 3,750 to 3,840 m','a 4.2 m lane'),(4898,'R'):('wrong shape','a large parking lot','a 3.4 m lane'),(3721,'L'):('wrong width','a wide gravel mouth','4.2 m, paved'),(5529,'R'):('wrong surface','paved, about 5 m','gravel, 3.4 m')},
'chimney':{(156,'R'):('wrong shape','a drive round a building and a parking lot about 20 m wide beside it','the drive alone, 4.2 m'),(2039,'L'):('wrong width','gravel lot 2,140 to 2,320 m, about 14 m wide','a 3.4 m lane')},
'swa':{(7495,'L'):('same road twice','one Waites Hollifield Road','two, 16 m apart, this one kinked through a yard'),(7511,'L'):('same road twice','the other half of the pair at 7,495 m',None),(11430,'R'):('wrong shape','the bridge over the creek is about 20 m earlier','a lane across the creek at the wrong place'),
 (10404,'L'):('does not exist','nothing visible; the lane lies on the race road\'s own edge',None),(11726,'R'):('merges wrong','flared mouth with a gravel island','a plain mouth, 5.5 m'),(11920,'R'):('wrong shape','the road lies 2 to 3 m beside the game\'s line',None),(5473,'L'):('wrong shape','a gravel lot','a 4.2 m lane')},
'beech':{(1098,'L'):('wrong shape','gravel pull-out 1,009 to 1,098 m, 8 m wide or more','a 3.4 m gravel lane'),(4256,'R'):('not decided','nothing visible',None),(9807,'R'):('not decided','deep shadow',None)},
'lure':{(0,'L'):('merges wrong','junction with several legs and islands','two mouths, one of them one-way'),(54,'L'):('merges wrong','see 0 m',None),(3594,'L'):('wrong shape','the drive is about 5 m further south','a lane that runs through a house'),(3489,'R'):('wrong shape','the road lies 4 to 5 m beside the game\'s line',None),
 (5084,'R'):('wrong width','about 10 m','4.2 m'),(9160,'R'):('wrong surface','a paved drive to a parking lot','a 3.4 m gravel lane'),(10960,'R'):('wrong shape','after the mouth it goes the other way',None),(6245,'L'):('not decided','nothing visible, trees over it',None),(3037,'L'):('not decided','nothing visible, trees over it',None)}}
# the race road itself, and what is missing: from, to, side, verdict, photo, game
T={'gap':[(3310,5265,'','wrong width','three lanes, one down and two up on the right, 3.6 m each, no median: 10 to 14 m between the edge lines','6.7 m, two lanes, partly on the right-hand half of the real road'),(0,130,'','wrong width','about 12 m with a left-turn lane','6.7 m'),(4003,4118,'L','missing','runaway truck bed: sand beside the road, 115 m long, with a paved strip','nothing'),(3858,3995,'L','missing','truck pull-off lane, its outer line 16 m left of the race line','nothing'),(4950,5095,'L','missing','truck pull-off lane, its outer line 16 m left of the race line','nothing'),(4120,4290,'L','missing','a paved lane behind the truck bed','nothing'),(3640,3690,'R','missing','pull-out','nothing'),(3540,3540,'L','missing','a gravel lane with a paved flare','nothing'),(4290,4290,'L','missing','a lane that leaves behind a guardrail','nothing'),(5225,5225,'R','missing','gravel drive','nothing'),(5265,5265,'R','missing','gravel drive','nothing'),(5285,5350,'L','missing','paved and gravel lay-by (in part the lane at 5,292 m)','nothing'),(5550,5650,'','wrong width','about 8.5 m','6.7 m')],
'brock':[(7790,9420,'','gate place','two to six lanes, median, two signalled junctions','before: 6.4 m, two lanes'),(9335,9335,'L','gate place','a paved drive on the far carriageway','nothing'),(6200,7300,'','wrong width','town street with curb and sidewalk on the left, 7 to 11 m, widest at Main Street (6,700 to 6,900 m)','6.4 m, no curb'),(5790,5890,'L','missing','Bass Lake parking lot','nothing')],
'swiss':[(2650,2760,'','missing','a road passes under the Parkway bridge','no road under it'),(20,60,'','missing','a road crosses under the bridge at the start','no road under it'),(9320,9380,'R','missing','parking lot','nothing'),(5000,5040,'L','missing','gravel drive (the game has it on the other side)','nothing')],
'brp':[(3600,3710,'L','missing','pull-out','nothing')],
'mtm':[(0,40,'','merges wrong','junction with a grass triangle','the lap starts on a plain road'),(4690,4790,'R','missing','parking lot','nothing'),(1310,1350,'R','missing','gravel pull-off','nothing'),(2420,2520,'R','missing','gravel pull-off','nothing'),(2930,2970,'R','missing','gravel pull-off','nothing'),(3300,3500,'R','missing','gravel pull-off','nothing')],
'chimney':[(1826,1890,'L','missing','parking bays along the road, about 14 m with them','a 4.2 m lane')],
'swa':[(0,40,'L','missing','parking lot','nothing')],
'beech':[(1700,1850,'L','missing','gravel pull-out','nothing'),(3250,3290,'L','missing','gravel pull-out','nothing'),(1420,1560,'R','missing','gravel pull-out','nothing'),(10690,10790,'R','missing','trailhead parking','nothing'),(40,70,'','missing','the Parkway crosses over the road on a bridge','no bridge'),(0,20,'R','missing','a mouth on the right at the start junction','nothing')],
'lure':[(5210,5600,'','wrong width','beach: parking bays on both sides, 12 to 25 m of pavement','7.0 m (the town file has lots and lanes; no paved bays along the road found in the code)'),(7200,7900,'','wrong width','village: parking bays on both sides, 12 to 25 m of pavement','7.0 m (as above)'),(10570,10610,'R','missing','pull-out','nothing'),(9280,9310,'R','missing','parking lot','nothing')]}
def rows():
    o=[]
    for pre in NAME:
        J=json.load(open(R+f'Assets/PSXRacing/Art/{ART[pre]}/{pre}_side.json')); ex=dict(S.get(pre,{}))
        for a,b,sd,v,ph,g in T.get(pre,[]): o.append((pre,a,b,sd,'the race road' if not sd else '-',ph,g,v))
        for r in J['roads']:
            st=round(r['st']); sd='R' if r['side']>0 else 'L'; k=(st,sd)
            g='%.1f m%s%s'%(r['w'],', gravel' if r['gravel'] else '',', one way' if r['oneway'] else '')
            e=ex.pop(k,None); nm=(r.get('name') or '').strip() or 'no name'
            if e: v,ph,gg=e; o.append((pre,st,st,sd,nm,ph,gg or g,v))
            else: o.append((pre,st,st,sd,nm,'as the game has it','%s'%g,'right'))
        if ex: print('NOT FOUND',pre,ex.keys())
    return o
if __name__=='__main__':
    from collections import Counter
    r=rows(); print(len(r)); print(Counter(x[7] for x in r)); print({p:dict(Counter(x[7] for x in r if x[0]==p)) for p in NAME})
