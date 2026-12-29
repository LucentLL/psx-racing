# mk10.sh : the package of the ten: traces -> joints -> paint plan -> curb cut-outs. K = package
export MSYS2_ARG_CONV_EXCL='*'; K="D:/Claude Code/scratch_1224/batch1/${1:-root10}"; T="D:/Claude Code/wt/lanes1224/tools/city/roadpaint"; F="$K/traces"; export PAINT_ZONES="$F"
for f in C:/Users/mcgee/PSXWork/lanes145/paint/b1/*.txt C:/Users/mcgee/PSXWork/lanes145/paint/b1/zones.json; do cp $f "$F/"; done; cp paintplan.py strips.py "$T/"
py -3 seam.py "$F" MK:T3 T3:T4 T4:TT TT:T5 T5:T6 T8:T9 BL:CA CA:CS
set --; for z in MC LR SB CS ST CP EB UC HX MK T3 T4 TT T5 T6 T8 T9 BL CA; do set -- "$@" "$F/$z.txt"; done
py -3 "$T/plan_bytes.py" pp10.bytes "$@" > pp10.log && tail -1 pp10.log && py -3 "$T/plan_curbs.py" pp10.bytes "$K/CityPlan/charlotte_islandplan.bytes" "$K/CityPlan/charlotte_outlines.bytes" "$K/Assets/PSXRacing/Resources/charlotte_paintplan.bytes" | tail -3; md5sum "$K/Assets/PSXRacing/Resources/charlotte_paintplan.bytes" | cut -c1-8
