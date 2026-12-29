# b1sheets.py [places] : reading sheets: <P>_m.jpg main strip (70 m a row, 21 px a m, half 10.5), <P>_l.jpg the two legs, w above e (92 m a row, 16.4 px a m, half 9.5)
import sys; A=sys.argv[1:]; sys.argv=['x']
import strips as S,paintzones as Z,json,os
from PIL import Image
V='C:/Users/mcgee/PSXWork/lanes145/paint/v/'; TR=os.environ.get('TRACE')
for p in A or ['MK','T3','T4','TT','T5','T6','T8','T9','BL','CA']:
    t=TR and TR+'/%s.txt'%p; r=Z.ZONES[p]['road'][0]; print(p,S.sheet(p,'u',int(r[0][0])-1,int(r[-1][0])+2,-1,10.5,V+p+'_m.jpg',21.,70.,trace=t),'from',int(r[0][0])-1,end=' ')
    I=[S.row(p+s,'u',4,97,0,9.5,16.3)[:3] for s in 'we' if p+s in Z.ZONES]
    if t:
        import paintplan
        for s,(im,D,px) in zip([s for s in 'we' if p+s in Z.ZONES],I): paintplan.draw(t,p+s,D,px,93)
    W=Image.new('RGB',(I[0][0].width,len(I)*(I[0][0].height+8))); [W.paste(i[0],(0,k*(i[0].height+8))) for k,i in enumerate(I)]; W.save(V+p+'_l.jpg',quality=92); print(W.size)
