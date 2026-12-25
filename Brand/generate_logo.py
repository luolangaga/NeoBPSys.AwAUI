"""Rasterize the original vector geometry into app PNG and Windows ICO, using 4x supersampling."""
from pathlib import Path
from PIL import Image,ImageDraw
root=Path(__file__).parent
S=8
N=128*S
def mask_poly(points):
 m=Image.new("L",(N,N));d=ImageDraw.Draw(m);d.polygon([(round(x*S),round(y*S)) for x,y in points],fill=255);return m
def cubic(a,b,c,d):
 return [((1-t)**3*a[0]+3*(1-t)**2*t*b[0]+3*(1-t)*t*t*c[0]+t**3*d[0],(1-t)**3*a[1]+3*(1-t)**2*t*b[1]+3*(1-t)*t*t*c[1]+t**3*d[1]) for t in [i/24 for i in range(1,25)]]
def gradient(a,b):
 g=Image.new("RGBA",(N,N));d=ImageDraw.Draw(g)
 for y in range(N):
  t=y/(N-1);d.line((0,y,N,y),fill=tuple(round(a[i]*(1-t)+b[i]*t) for i in range(3))+(255,))
 return g
out=Image.new('RGBA',(N,N))
plate=Image.new('L',(N,N));ImageDraw.Draw(plate).rounded_rectangle((6*S,6*S,122*S,122*S),radius=28*S,fill=255)
out.paste(gradient((37,42,54),(16,19,25)),(0,0),plate)
d=ImageDraw.Draw(out);d.rounded_rectangle((6*S,6*S,122*S,122*S),radius=28*S,outline=(66,73,88,255),width=round(1.5*S))
points=[(38,28),(91,28),(85,43),(51,43),(47,56),(65,56)]
points+=cubic((65,56),(84,56),(95,67),(95,84))
points+=cubic((95,84),(95,101),(81,111),(63,111))
points+=cubic((63,111),(47,111),(34,104),(29,90))
points+=[(42,84)];points+=cubic((42,84),(46,94),(53,98),(63,98))
points+=cubic((63,98),(73,98),(81,93),(81,84))
points+=cubic((81,84),(81,75),(74,70),(62,70));points+=[(33,70)]
out.paste(gradient((255,110,114),(235,40,74)),(0,0),mask_poly(points))
out.paste((118,215,255,255),(0,0,N,N),mask_poly([(95,28),(105,28),(100,40),(90,40)]))
image=out.resize((256,256),Image.Resampling.LANCZOS)
image.save(root/'NeoBP.png',optimize=True)
image.save(root/'NeoBP.ico',sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])