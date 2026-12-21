from PIL import Image, ImageDraw
S=1024
def logo():
    img=Image.new("RGBA",(S,S),(0,0,0,0))
    # vertical gradient violet
    grad=Image.new("RGBA",(S,S))
    top=(167,139,250); bot=(109,40,217)
    gd=ImageDraw.Draw(grad)
    for y in range(S):
        t=y/(S-1)
        gd.line([(0,y),(S,y)],fill=tuple(int(top[i]*(1-t)+bot[i]*t) for i in range(3))+(255,))
    mask=Image.new("L",(S,S),0)
    ImageDraw.Draw(mask).rounded_rectangle([40,40,S-40,S-40],radius=230,fill=255)
    img.paste(grad,(0,0),mask)
    d=ImageDraw.Draw(img)
    # keycap outline
    d.rounded_rectangle([200,230,S-200,S-170],radius=110,outline=(255,255,255,255),width=58)
    # keycap bottom lip
    # equalizer bars inside
    cx=S//2; w=62; gap=46
    heights=[150,290,210]
    xs=[cx-w-gap-w//2, cx-w//2, cx+w//2+gap]
    base=(230+S-170)//2+15
    for x,h in zip(xs,heights):
        d.rounded_rectangle([x,base-h//2,x+w,base+h//2],radius=w//2,fill=(255,255,255,255))
    return img
L=logo()
L.save("/tmp/logo/logo.png")
sizes=[16,20,24,32,40,48,64,128,256]
L.resize((256,256),Image.LANCZOS).save("/tmp/logo/app.ico",sizes=[(s,s) for s in sizes])
for s in (16,32):
    L.resize((s,s),Image.LANCZOS).resize((s*8,s*8),Image.NEAREST).save(f"/tmp/logo/prev{s}.png")
L.resize((256,256),Image.LANCZOS).save("/tmp/logo/prev256.png")

def small():
    img=Image.new("RGBA",(S,S),(0,0,0,0))
    grad=Image.new("RGBA",(S,S)); gd=ImageDraw.Draw(grad)
    top=(167,139,250); bot=(109,40,217)
    for y in range(S):
        t=y/(S-1); gd.line([(0,y),(S,y)],fill=tuple(int(top[i]*(1-t)+bot[i]*t) for i in range(3))+(255,))
    mask=Image.new("L",(S,S),0); ImageDraw.Draw(mask).rounded_rectangle([0,0,S-1,S-1],radius=220,fill=255)
    img.paste(grad,(0,0),mask)
    d=ImageDraw.Draw(img)
    w=150; gap=90; cx=S//2
    xs=[cx-w-gap-w//2, cx-w//2, cx+w//2+gap]; hs=[360,640,480]
    for x,h in zip(xs,hs):
        d.rounded_rectangle([x,S//2-h//2,x+w,S//2+h//2],radius=w//2,fill=(255,255,255,255))
    return img
Sm=small()
imgs={s:(Sm if s<=24 else L).resize((s,s),Image.LANCZOS) for s in sizes}
imgs[256].save("/tmp/logo/app.ico",format="ICO",sizes=[(s,s) for s in sizes],append_images=[imgs[s] for s in sizes if s!=256])
for s in (16,24):
    imgs[s].resize((s*8,s*8),Image.NEAREST).save(f"/tmp/logo/prev{s}.png")
