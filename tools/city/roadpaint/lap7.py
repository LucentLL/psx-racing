# lap7.py : the six roadways of the University City lap as profiles -> dict name -> Road
import sys; sys.argv=['x']; import streetnum as S,roadline as RL,profile as PF,json,csv,collections
def roads(verbose=True):
    c=S.city(); u=json.load(open('tmp/uclap.json')); I=set(u['lap'])|set(u['opp']); CH,P=RL.chains(c); rd=PF.Read(c,['rd10/race7.txt','rd10/pile_a.txt','rd10/pile_b.txt']); LN=PF.table(['tmp/race_lines.tsv','tmp/lap_opp_lines.tsv']); O={}; PF.Road.sig=PF.signals('D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/charlotte_city.bytes')
    OC={}; CB=list(csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/curbs_c7.tsv',encoding='utf-8'),delimiter='\t'))
    MPH={int(r['piece']):float(r['speed_mph'] or 0) for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t')}
    for nm,lead in(('Harris out',2179),('Harris back',3167),('University west',9716),('University east',4059),('Tryon north',2269),('Tryon south',14495)):
        ch=next(h for h in CH if any(i==lead for i,_ in h)); k=[j for j,(i,f) in enumerate(ch) if i in I]; ch=ch[k[0]:k[-1]+1]; m=max(MPH.get(i,0) for i,_ in ch); O[nm]=PF.Road(c,ch,P,rd,LN,m,nm)
        if nm not in OC: OC[nm]=[(float(r['x']),float(r['z'])) for r in CB if r['what']=='curb' and r['edge'].startswith('outer') and 'with the lane' not in r['source'] and int(r['piece']) in {i for i,_ in ch}]
        MC=[(float(r['x']),float(r['z'])) for r in CB if r['what']=='curb' and r['edge'].startswith('median') and int(r['piece']) in {i for i,_ in ch}]
        O[nm].shoulder(OC[nm]); O[nm].curbs(OC[nm],MC); O[nm].fit(LN,c,300.); O[nm].shoulder(OC[nm])
        if verbose: print(O[nm].report(),flush=True)
        if verbose: print('   shoulder at the right: county curb %.2f m beyond the outer lane, used %.2f m'%(O[nm].shm or 0,O[nm].shR))
        F=O[nm].check()
        if verbose or F: print('CHECK %s: %d of %d places every 10 ft fail'%(nm,len(F),int(O[nm].L/3)),[(a,b,x,y) for (a,b,(x,y)) in PF.runs([(w,round(m)) for q,w,m in F])][:0],' '.join('%d %s %.1f'%f for f in F[::4])[:700],flush=True)
    return O,c
if __name__=='__main__': roads()
