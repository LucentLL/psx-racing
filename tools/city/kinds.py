# WHAT THE "SHOPS" REALLY ARE (SMALL BUILDINGS 17, agent BLDGCLT, 2026-12-23, PSX_CITY_SMALLBLDG3 letter k).
# export_osm.mjs makes a shop of every building that says nothing but building=yes. 3,959 of them stand in the tiles the game bakes; 1,527 have a
# class row (lowrise.py), 654 are flats (flatuse.py). kinds.tsv says what about 1,300 of the others are: a point inside the building and one byte.
#   1 works / storage   3 church   4 school, day care   5 flats   8 office, clinic, hall   9 house, duplex, town house   10 small public building   11 inn
#
#   py -3 tools/city/kinds.py          kinds.tsv -> Assets/PSXRacing/Resources/charlotte_kinds.bytes ("KIN1", a count, x int32, z int32, kind byte)
#
# HOW kinds.tsv WAS MADE: each footprint against a local copy of Mecklenburg County's commercial and single-family impervious surveys (never the live
# services); what a record says a place is was sorted into the eight kinds by hand. Only the kind is kept: no name, no outline, nothing of the survey.
# A building with no record is a house where houses stand round it, stays a shop on a wide road among shops, and is a plain shed elsewhere.
# Churches and schools are the look the city already has; no real one is copied (the owner's rule of 2026-12-04).
# Credit: Mecklenburg County GIS; OpenStreetMap contributors.
import collections, os, struct
H = os.path.dirname(os.path.abspath(__file__))
rows = [tuple(map(int, l.split())) for l in open(os.path.join(H, "kinds.tsv")) if l.strip() and l[0] != "#"]
assert len({r[:2] for r in rows}) == len(rows) and all(r[2] in (1, 3, 4, 5, 8, 9, 10, 11) for r in rows)
out = os.path.join(H, "..", "..", "Assets", "PSXRacing", "Resources", "charlotte_kinds.bytes")
open(out, "wb").write(b"KIN1" + struct.pack("<i", len(rows)) + b"".join(struct.pack("<iiB", *r) for r in rows))
print("wrote", len(rows), "rows", sorted(collections.Counter(r[2] for r in rows).items()))
