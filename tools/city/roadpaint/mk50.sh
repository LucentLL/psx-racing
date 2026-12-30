# mk50.sh KIT : mk40.sh with the fifth ten (LIST5) behind it
export MSYS2_ARG_CONV_EXCL='*'; X="D:/Claude Code/scratch_1224/batch1"; N="$X/$1"; R="$N/Assets/PSXRacing/Resources"
export ZL="MC LR SB CS ST CP EB UC HX MK T3 T4 TT T5 T6 T8 T9 BL CA LV BV GS MO SC WN TN TE TH LD C4 CM B4 B3 BM W4 WT W5 B5 B6 B7 B8 B9 C9 D4 MD PK SL SO RS SP KS KT WD WQ WE AR TM CQ TZ"
export SEAMS="GS:BV BV:LV LV:MK MK:T3 T3:T4 T4:TT TT:T5 T5:T6 T6:ST ST:T8 T8:T9 T9:TN TN:TE TE:TH TH:LD MO:GS SC:MO BL:CA BM:B3 B3:B4 W4:WT WT:W5 B5:B6 B6:B7 B7:B8 B8:B9 RS:SO SO:AR SP:RS KS:SP TM:WE WQ:WD WD:KT"
export CLOSE="967+ 967- 968- 14179-"   # parking lanes over the whole block (the coordinator, 12-28 22:51); the others are strips of parking20.txt / parking30.txt
sh mk10.sh $1
py -3 -W ignore "D:/Claude Code/wt/ground/tools/city/ring_paint.py" "$R/charlotte_paintplan.bytes" "$R/charlotte_paintplan.bytes" C:/Users/mcgee/PSXWork/batch1/from_ground/rings10/all_paint.json | tail -2
md5sum "$R/charlotte_paintplan.bytes" | cut -c1-8
