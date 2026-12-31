# runalb.sh TAG : Albemarle Road by program on paper: plan, borders, own checks
cd "/d/Claude Code/scratch_1224/lanes"; . ./stopif.sh; S=C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources
export CITYNAME="Albemarle Road" STAY0="$(cat tmp/alb_stay0.txt)" LAP=lapcity LAPCITY=$S/charlotte_city.bytes CPLAN=$S/charlotte_laneplan_read.bytes PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1
unset HO SHOP; py -3 lo.py py -3 -u -W ignore prof2plan.py $CPLAN $LAPCITY "D:/Claude Code/scratch_1224/lanes/tmp/alb_$1.bytes" < /dev/null > tmp/alb_$1.log 2>&1; echo exit $?; tail -30 tmp/alb_$1.log | cut -c1-500; md5sum tmp/alb_$1.bytes
