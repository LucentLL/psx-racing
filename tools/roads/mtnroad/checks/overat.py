# overat.py <wide.json> <csv> <from> <to> : each racer's looks past the edge there: time, place, across, room, speed, and who is within 14 m
import sys,json,csv,numpy as np
d=json.load(open(sys.argv[1])); a,b=map(float,sys.argv[3:5]); s=d['from']+4*np.arange(len(d['wl'])); R=[r for r in csv.DictReader(open(sys.argv[2]))]
for r in R: r['t']=float(r['t']);r['s']=float(r['s']);r['lat']=float(r['lat']);r['kmh']=float(r['kmh'])
last={}
for r in R:
    if r['car'].startswith('TRAFFIC') or not a<=r['s']<=b: continue
    room=min(np.interp(r['s'],s,d['wr'])-r['lat'],r['lat']+np.interp(r['s'],s,d['wl']))
    if room<.35 and r['t']-last.get(r['car'],-9)>.6:
        last[r['car']]=r['t']; n=[(q['car'][:22],round(q['s']-r['s']),round(q['lat']-r['lat'],1),round(q['kmh'])) for q in R if q is not r and q['car']!=r['car'] and abs(q['t']-r['t'])<.11 and abs(q['s']-r['s'])<14]; print('%.1f s %s at %d m %+.1f room %.1f %d km/h'%(r['t'],r['car'],r['s'],r['lat'],room,r['kmh']),n[:4])
