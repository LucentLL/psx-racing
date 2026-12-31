# legsheet.sh LEGS.json NAME FROM TO OUT.jpg [PX] : photo | new road with the main street's paint, two rows
cd "/d/Claude Code/scratch_1224/lanes"; . ./stopif.sh; py -3 - "$1" <<'P'
import json,sys; json.dump(json.load(open('tmp/alb_strips.json' if not __import__('os').environ.get('MAIN') else __import__('os').environ['MAIN']))+json.load(open(sys.argv[1])),open('tmp/_all.json','w'))
P
rm -f tmp/_a*.jpg; py -3 lo.py py -3 -W ignore paintsheet.py tmp/_all.json ${SV:-tmp/albleg_survey.pkl} tmp/_a.jpg $2 $3 $4 ${6:-12} ${OR:--13 15} < /dev/null | tail -1; cp tmp/_a.jpg "$5"
