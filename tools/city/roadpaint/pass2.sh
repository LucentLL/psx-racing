# pass2.sh : readings -> table -> machine comparison -> who waits
py -3 lo.py py -3 rd10.py < /dev/null | cut -c1-100
py -3 lo.py py -3 two10b.py < /dev/null
py -3 lo.py py -3 holds.py < /dev/null
date +%H:%M
