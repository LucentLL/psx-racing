# lap7.py : the six roadways of the University City lap as profiles -> dict name -> Road. EXT = pieces of the neighbor street before and after the lap, so that lanes, edges and median run on into it
EXT={'Harris out':(0,1),'Harris back':(1,0),'University west':(5,0),'University east':(0,6),'Tryon south':(0,2)}
MORE={'Harris back':[6378,13942,13943]}   # behind the lap under another street name
TODAY='D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/'; TW='tmp/e7_ways.txt'   # today's street file, lane plan and car lanes of the neighbors
import sys; sys.argv=['x']; import streetnum as S,roadline as RL,profile as PF,json,csv,collections
def roads(verbose=True):
    c=S.city(); u=json.load(open('tmp/uclap.json')); I=set(u['lap'])|set(u['opp']); CH,P=RL.chains(c); rd=PF.Read(c,['rd10/race7.txt','rd10/pile_a.txt','rd10/pile_b.txt','rd10/ext7.txt']); LN=PF.table(['tmp/race_lines.tsv','tmp/lap_opp_lines.tsv','tmp/ext_lines.tsv','tmp/ext_lines2.tsv']); O={}; PF.Road.sig=PF.signals('D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/charlotte_city.bytes')
    OC={}; CB=list(csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/curbs_c7.tsv',encoding='utf-8'),delimiter='\t'))
    MPH={int(r['piece']):float(r['speed_mph'] or 0) for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t')}
    for nm,lead in(('Harris out',2179),('Harris back',3167),('University west',9716),('University east',4059),('Tryon north',2269),('Tryon south',14495)):
        ch=next(h for h in CH if any(i==lead for i,_ in h)); k=[j for j,(i,f) in enumerate(ch) if i in I]; x0,x1=EXT.get(nm,(0,0)); ch=ch[k[0]-x0:k[-1]+1+x1]+[(i,True) for i in MORE.get(nm,())]; m=max(MPH.get(i,0) for i,_ in ch); O[nm]=PF.Road(c,ch,P,rd,LN,m,nm)
        if nm not in OC: OC[nm]=[(float(r['x']),float(r['z'])) for r in CB if r['what']=='curb' and r['edge'].startswith('outer') and 'with the lane' not in r['source'] and int(r['piece']) in {i for i,_ in ch}]
        MC=[(float(r['x']),float(r['z'])) for r in CB if r['what']=='curb' and r['edge'].startswith('median') and int(r['piece']) in {i for i,_ in ch}]
        O[nm].shoulder(OC[nm]); O[nm].curbs(OC[nm],MC); O[nm].fit(LN,c,300.); O[nm].shoulder(OC[nm]); MV=O[nm].width_by_curbs(OC[nm],MC); JO=[O[nm].join(c,e,TW,TODAY) for e in(0,1)]
        if verbose: print(O[nm].report(),flush=True)
        if verbose: print('   shoulder at the right: county curb %.2f m beyond the outer lane, used %.2f m'%(O[nm].shm or 0,O[nm].shR))
        if verbose: print('   the road moves over:',MV,' beside right-turn lanes:',{k:[round(x/.3048) for x in v] for k,v in O[nm].shk.items()}); print('   runs into the next street:',JO)
        F=O[nm].check()
        if verbose or F: print('CHECK %s: %d of %d places every 10 ft fail'%(nm,len(F),int(O[nm].L/3)),[(a,b,x,y) for (a,b,(x,y)) in PF.runs([(w,round(m)) for q,w,m in F])][:0],' '.join('%d %s %.1f'%f for f in F[::4])[:700],flush=True)
    return O,c
if __name__=='__main__': roads()
