# legs.sh OUT leg.. : readings rd10/legs/<leg>.txt -> tmp/OUT.json (lines, fitted, one shared dash count); stop bars stay with the main street's file, rail bars come along
cd "/d/Claude Code/scratch_1224/lanes"; O=$1; shift; L=""; for n in "$@"; do L="$L $n=rd10/legs/$n.txt"; done; SV=${SV:-tmp/albleg_survey.pkl}; MF=${MF:-C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle}
. ./stopif.sh; py -3 lo.py py -3 -W ignore streetread.py tmp/${O}_s.json $L < /dev/null 2>&1 | tail -${T:-12}
. ./stopif.sh; py -3 lo.py py -3 -W ignore photofit.py tmp/${O}_s.json $MF $SV tmp/${O}_f0.json < /dev/null 2>&1 | grep -v "^   Alb" | head -40
py -3 - $O <<'P'
import json,sys; o=sys.argv[1]; J=json.load(open('tmp/%s_f0.json'%o)); K=[q for q in J if any(w in q['road'] for w in('_leg_','gl_','al_'))]
import math
for q in K:
    if '14173r' in q['road'] and q['kind']=='diagonal': q['kind'],q['width']='cross line',.6
    if '14173r' in q['road'] and q['kind']=='arrow' and q['style']=='through': d=q['dir']; g=math.radians(38); q['dir']=[d[0]*math.cos(g)-d[1]*math.sin(g),d[0]*math.sin(g)+d[1]*math.cos(g)]; q['note']='lane ends here: arrow points 38 degrees to the left'
print(len(K),'items of legs'); json.dump(K,open('tmp/%s_f.json'%o,'w'))
P
. ./stopif.sh; py -3 lo.py py -3 -u -W ignore dashcount.py tmp/${O}_f.json tmp/$O.json tmp/dash_$O.tsv < /dev/null 2>&1 | tail -3
