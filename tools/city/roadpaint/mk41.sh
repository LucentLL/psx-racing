# mk4.sh : lane plan of version 4.1 written anew and looked through
cd "/d/Claude Code/scratch_1224/lanes"; . ./stopif.sh; export PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1; R4=C:/Users/mcgee/PSXWork/lanes145/uc41/Assets/PSXRacing/Resources
timeout 115 py -3 lo.py py -3 -W ignore prof2plan.py C:/Users/mcgee/PSXWork/batch1/from_ground/uc_ring_street/charlotte_laneplan_read.bytes $R4/charlotte_city.bytes $R4/charlotte_laneplan_read.bytes < /dev/null > tmp/p2p4.log 2>&1 || tail -4 tmp/p2p4.log
grep "^CHECK\|^WARN\|Error" tmp/p2p4.log | cut -c1-300
timeout 100 py -3 lo.py py -3 -W ignore planlines.py $R4/charlotte_city.bytes $R4/charlotte_laneplan_read.bytes tmp/lc4.tsv all < /dev/null 2>&1 | cut -c1-170
