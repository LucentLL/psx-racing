# NC OneMap orthoimagery crops for the ground scorecard (reference only; scratch, never the repo or game).
# Each box (game x0, z0, size m) is fetched in a PROJECTED frame (UTM 17N, EPSG:32617) with the image
# size matching the bbox's aspect, so metres are square. Usage: fetch_aerials.py <places.tsv> <outdir> [disc x0 z0 size]
import os, sys, time, urllib.request
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from geo import game_to_utm

URL = "https://services.nconemap.gov/secure/rest/services/Imagery/Orthoimagery_Latest/ImageServer/exportImage"


def fetch(x0, z0, size, out, mpp):
    if os.path.exists(out) and os.path.getsize(out) > 5000: return 'cached'
    m = 4.0
    cs = [game_to_utm(x0 - m, z0 - m), game_to_utm(x0 + size + m, z0 - m), game_to_utm(x0 - m, z0 + size + m), game_to_utm(x0 + size + m, z0 + size + m)]
    E0 = min(c[0] for c in cs); E1 = max(c[0] for c in cs); N0 = min(c[1] for c in cs); N1 = max(c[1] for c in cs)
    W = int(round((E1 - E0) / mpp)); H = int(round((N1 - N0) / mpp))
    q = f"bbox={E0:.2f},{N0:.2f},{E1:.2f},{N1:.2f}&bboxSR=32617&imageSR=32617&size={W},{H}&format=jpg&f=image"
    req = urllib.request.Request(URL + "?" + q, headers={"User-Agent": "Mozilla/5.0 (compatible; map-check)"})
    with urllib.request.urlopen(req, timeout=120) as r:
        data = r.read()
    with open(out, 'wb') as f: f.write(data)
    with open(out + '.box', 'w') as f: f.write(f"{E0} {N0} {E1} {N1} {W} {H}\n")
    return len(data)


if __name__ == '__main__':
    places, outdir = sys.argv[1], sys.argv[2]
    os.makedirs(outdir, exist_ok=True)
    if len(sys.argv) > 3:
        x0, z0, size = map(float, sys.argv[3:6])
        print('disc', fetch(x0, z0, size, os.path.join(outdir, 'disc.jpg'), 1.0))
        sys.exit(0)
    for line in open(places).read().splitlines()[1:]:
        pid, kind, cx, cz, x0, z0, size = line.split('\t')
        try:
            print(pid, fetch(float(x0), float(z0), float(size), os.path.join(outdir, pid + '.jpg'), 0.5))
        except Exception as ex:
            print(pid, 'FAILED', ex)
        time.sleep(0.3)
