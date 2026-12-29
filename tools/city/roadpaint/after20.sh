# after20.sh TAG BIN : root20 made new (curbs of MEDIANS, closed curbs and paved spots of GROUND, parking file, paint) and driven: traffic sim/cg_TAG, rivals sim/rl_TAG, checks chk_TAG.txt
export MSYS2_ARG_CONV_EXCL='*'; X="D:/Claude Code/scratch_1224/batch1"; K="$X/root20"; R="$K/Assets/PSXRacing/Resources"; G=C:/Users/mcgee/PSXWork/batch1/from_ground; export PAINT_ZONES="$K/traces"
cp C:/Users/mcgee/PSXWork/medians145/kit21/traces/curbs6.txt C:/Users/mcgee/PSXWork/medians145/kit21/traces/chains6.txt "$K/traces/"; py -3 ctrace.py "$K"
cp $G/charlotte_pavespots.bytes "$K/CityPlan/"; cmp $G/outlines20/charlotte_outlines.bytes "$K/CityPlan/charlotte_outlines.bytes" && echo "outlines: GROUND's newest"
[ -f curbopen72.bytes ] || cp "$R/charlotte_curbopen.bytes" curbopen72.bytes; py -3 C:/Users/mcgee/PSXWork/ground/j145/addshut.py curbopen72.bytes "$R/charlotte_curbopen.bytes" $G/curbshut_ground.tsv
CTR="$R/charlotte_curbtrace.bytes" py -3 curbpark.py "$R/charlotte_city.bytes" "$R/charlotte_laneplan_read.bytes" "$K/CityPlan/charlotte_islandplan.bytes" parking20.txt cp20.bytes tmp/parking20.tsv; cp cp20.bytes "$R/charlotte_curbpark.bytes"
sh mk20.sh root20 > mk20.log 2>&1; grep "Error\|closed" mk20.log; tail -1 mk20.log
RT=root20 CF=cars20.txt sh cars10.sh cg_$1 $2 1 "PSX_CITY_CURBPARK=1;" > c_$1.log 2>&1; tail -1 c_$1.log | cut -c1-160
sh race20.sh rl_$1 $2 root20 1 1 > r_$1.log 2>&1; tail -2 r_$1.log
sh chk20.sh cg_$1 rl_$1 > chk_$1.txt 2>&1; date +%H:%M
