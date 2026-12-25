from PIL import Image
from pathlib import Path
import sys,json
p=Path(sys.argv[1]);rows=[]
for f in sorted(p.glob('breathe-*.png')):
 im=Image.open(f).convert('RGB');pts=[(x,y) for y in range(450,680) for x in range(880,1140) if (lambda c:c[0]>160 and c[1]<90 and c[2]<90)(im.getpixel((x,y)))]
 rows.append({'frame':f.name,'bbox':[min(x for x,y in pts),min(y for x,y in pts),max(x for x,y in pts),max(y for x,y in pts)],'redPixels':len(pts)})
print(json.dumps(rows));assert len({tuple(x['bbox']) for x in rows})>=2
(p/'breathe-proof.json').write_text(json.dumps(rows,indent=2))