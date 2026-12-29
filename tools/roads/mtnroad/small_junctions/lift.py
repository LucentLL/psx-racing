# lift.py <in.jpg> <out.jpg> [sigma] : shade lifted by local contrast
import sys,numpy as np; from PIL import Image; from scipy.ndimage import gaussian_filter
I=np.asarray(Image.open(sys.argv[1]).convert('RGB')).astype(float); S=float(sys.argv[3]) if len(sys.argv)>3 else 35; g=I.mean(2); m=gaussian_filter(g,S); s=np.sqrt(gaussian_filter((g-m)**2,S))+5; Image.fromarray(np.clip(I+(((g-m)/s*36+118)-g)[...,None],0,255).astype('uint8')).save(sys.argv[2],quality=90)
