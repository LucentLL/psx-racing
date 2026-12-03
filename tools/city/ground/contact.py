import os, sys
from PIL import Image
H = os.path.dirname(os.path.abspath(__file__)); run = sys.argv[1]
kinds = ['uptown_block', 'strip_mall', 'big_box', 'office_park', 'industrial', 'school', 'church', 'apartments', 'house_street', 'highway_verge', 'interchange']
os.makedirs(os.path.join(H, 'proof', 'contact'), exist_ok=True)
for k in kinds:
    ims = []
    for i in range(1, 5):
        p = os.path.join(H, run, 'sheets', f'{k}_{i:02d}.png')
        if os.path.exists(p):
            im = Image.open(p); ims.append(im.resize((im.width * 2 // 3, im.height * 2 // 3)))
    if not ims: continue
    s = Image.new('RGB', (ims[0].width, sum(i.height for i in ims)), (255, 255, 255))
    y = 0
    for im in ims: s.paste(im, (0, y)); y += im.height
    s.save(os.path.join(H, 'proof', 'contact', f'contact_{k}.jpg'), quality=85)
print('ok')
