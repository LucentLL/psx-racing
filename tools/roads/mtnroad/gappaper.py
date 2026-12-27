import numpy as np
z=np.load('gap_lines.npz'); s=z['s']
at=lambda k,q: float(np.interp(q,s,z[k]))
o=['GILLESPIE GAP (NC 226), 3,250 to 5,500 m of the lap, read from the NC OneMap photo (12 px a metre), on paper only (MTNROADS, 12-26)',
'v = metres right of the race line. Yellow = double yellow line, left / right = white edge lines, dash = the broken line between the two climbing lanes. Lines traced by a least-cost path and looked at over the photo, +-0.15 m where the sun is on them, +-0.4 m under trees (3,250 to 3,380, 3,570 to 3,640, 4,460 to 4,640, 4,750 to 4,980 m, right side). Pavement ends 0.5 to 1.5 m past the edge lines.',
'The climb is on the right (race direction): one lane down, two lanes up, 3.6 m each, no median anywhere: yellow line only.','',
'station | left | yellow | dash | right | edge line to edge line | the game today: 6.7 m, -3.35 to +3.35']
for q in range(3260,5501,40):
    three=3400<=q<=5265; l,y,d,r=[at(k,q) for k in('left','yellow','dash','right')]
    o.append(f"{q:,} | {l:.1f} | {y:.1f} | {d:.1f} | {r:.1f} | {r-l:.1f} m, {'3' if three else '2'} lanes" if three else f"{q:,} | {l:.1f} | {y:.1f} | - | {r:.1f} | {r-l:.1f} m, 2 lanes"+(' (widening)' if 3310<q<3400 else ''))
o+=['','WHAT ELSE STANDS THERE (station, side, metres right of the line)',
'3,310 to 3,400: the road opens from two lanes to three on the right; the broken line begins at about 3,400',
'3,590 to 3,680 L: the downhill lane is 6 to 7 m wide on the inside of the bend',
'3,530 to 3,550 L: paved flare 8 m deep to a gravel lane (to -18)   |   3,640 to 3,690 R: pull-out, to +13, gravel at the back',
'3,820 to 3,860 L: gravel apron 5 to 8 m beside the road   |   3,858 to 3,995 L: truck pull-off lane, outer white line down to -16 at 3,900 to 3,950, broken line towards the road at both ends',
'4,003 to 4,118 L: runaway truck bed, sand in ribs, -15.5 to -7, 115 m long, with a paved strip of 1.6 m beside it   |   4,120 to 4,290 L: paved lane behind the bed, outer line at -13.5, a painted wedge from 4,120 to 4,225, broken line 4,225 to 4,290',
'4,265 to 4,300 L: a lane leaves to the left behind a guardrail (to -14 and beyond)',
'4,300 to 4,425 L: guardrail at -9   |   4,425 to 4,475 L: gravel lay-by, to -17   |   4,465 to 4,565 L: guardrail at -10',
'4,600 to 4,970 L: guardrail 1.5 to 2 m past the edge line, a second wall of rail or shadow at 4,745 to 4,840',
'4,950 to 5,095 L: truck pull-off lane, outer white line down to -16 at 5,000 to 5,040, broken line at both ends   |   5,075 to 5,210 L: guardrail at -8.5',
'5,100 to 5,270: the climbing lane runs out to the right, its broken line meets the edge line at about 5,265; from there two lanes',
'5,225 R and 5,265 R: two gravel drives, mouths 6 and 10 m wide   |   5,285 to 5,350 L: paved and gravel lay-by, to -19, with a gravel lane going on   |   5,410 R: gravel drive (the game has it at 5,420: Four Wheel Drive)',
'side road mouths in the game against this: 4,454 L is the gravel lay-by (wrong shape), 5,292 L the second lay-by (wrong shape), 5,420 R right; the lane at 3,540 L, the lane at 4,290 L and the drives at 5,225 R and 5,265 R are missing']
open('GAP_READING.txt','w').write('\n'.join(o)+'\n'); print('\n'.join(o[5:30]))
