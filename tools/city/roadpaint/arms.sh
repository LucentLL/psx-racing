# arms.sh N : one more round: traffic without the paint plan, lanes of the arms moved onto the photo's lanes, check
export MSYS2_ARG_CONV_EXCL='*'; K="D:/Claude Code/scratch_1224/batch1/root10"; D="$K/traces"; R="$K/Assets/PSXRacing/Resources"; S=C:/Users/mcgee/PSXWork/lanes145/sim
ID="510 764 967 14180 1307 8941 11472 2871 6258 6419 579 6120 16403 6259 620 5905 13622 763 5906 16823 16828 437 703 16456 16457 535 887 16458 13644 15294 21431 21432 25047 2207 21367 23002"
sh cars10.sh cg_t10$1 cs_m95 0 | grep "^E " ; py -3 armshift.py $S/cg_t10$1/ways.txt "$R/charlotte_city.bytes" "$R/charlotte_laneplan_read.bytes" "$D" lp_b$1.bytes $ID | tail -n +2 | cut -c1-140
py -3 lanetrk.py $S/cg_t10$1/ways.txt "$D" MK MKw MKe T3 T3w T3e T4 T4w T4e TT TTw TTe T5 T5w T5e T6 T6w T6e T8 T8w T8e T9 T9w T9e BL BLw BLe CA CAw CAe | grep -v "faults 0$"
