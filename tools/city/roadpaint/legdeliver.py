# legdeliver.py MAIN(albemarle) PART.json.. : the legs in one file, road names in words, field leg; letters of words with their size
import json,sys,csv,collections,re
M={'al_2319r':('Road at 2,319 south leg','2319r'),'al_7848l':('Entrance at 7,848 north leg','7848l'),'al_12066l':('Road at 12,066 north leg','12066l'),'al_12437l':('Road at 12,437 north leg','12437l'),'al_13078l':('Road at 13,078 north leg','13078l'),'al_13671r':('Entrance at 13,671 south leg','13671r'),'al_14173l':('Blair Road north leg','14173l'),'al_2906l':('Entrance at 2,906 north leg','2906l'),'al_2906r':('Entrance at 2,906 south leg','2906r'),'gl_4':('Winterhaven Drive north leg','3762l'),'gl_5':('Winterhaven Drive south leg','3762r'),'gl_7':('Regal Oaks Drive south leg','4113r'),'gl_15':('Lawyers Road south leg','4748r')}
NAME={}; W=dict(l='left',r='right')
for r in csv.reader(open('C:/Users/mcgee/PSXWork/batch1/from_medians/chains/legs.tsv',encoding='utf-8'),delimiter='\t'):
    if r[0] not in('-','name'): NAME[r[0]]=r[4]
CO=json.load(open('tmp/legside.json')) if __import__('os').path.exists('tmp/legside.json') else {}
O=[]
for f in sys.argv[2:]:
    for o in json.load(open(f)):
        ks=re.findall(r'(gl_\d+|[a-z0-9]+_leg_-?\d+[lr]|al_\d+[lr])',o['road']); k=ks[0]
        if k in M: o['road'],o['leg']=M[k]
        else: o['leg']=k.split('_')[-1]; o['road']=(NAME.get(k) or 'entrance at '+k)+', '+W[k[-1]]+' leg'
        if o['kind']=='word' and o['style']!='BIKE': o.update(letter_height=2.4,letter_width=.42 if o['style']=='ONLY' else .46,letter_gap=.24)
        O.append(o)
D=__import__('os').environ.get('OUT') or 'C:/Users/mcgee/PSXWork/batch1/from_lanes/%s_paint/%s_legs.json'%(sys.argv[1],sys.argv[1]); json.dump(O,open(D,'w')); print(D,len(O)); [print('  ',k,v) for k,v in collections.Counter(o['leg']+' '+o['road'] for o in O).items()]
