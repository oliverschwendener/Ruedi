import re
R='M350 724 V300 H515 A130 130 0 0 1 515 560 H350 M515 560 L690 724'
MINT='#26FF8D'
def lerp(a,b,t): return a+(b-a)*t
def hx(h): return tuple(int(h[i:i+2],16) for i in (1,3,5))
def mix(c1,c2,t): a,b=hx(c1),hx(c2); return '#%02X%02X%02X'%tuple(round(lerp(a[i],b[i],t)) for i in range(3))
def key(base,top,c_bot,c_side,c_top,n=28,curve=0.7):
    out=[]
    for i in range(n+1):
        t=i/n; x,y,w,h,r=[lerp(base[k],top[k],t) for k in range(5)]
        out.append(f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" rx="{r:.1f}" fill="{mix(c_bot,c_side,t**curve)}"/>')
    x,y,w,h,r=top
    out.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{c_top}"/>')
    return "".join(out)
def legend(col,cx=512,cy=442,sc=0.5,w=96):
    return f'<g transform="translate({cx} {cy}) scale({sc}) translate(-520 -512)"><path fill="none" d="{R}" stroke="{col}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/></g>'
def wrap(bg1,bg2,body):
    return f'''<svg width="1024" height="1024" viewBox="0 0 1024 1024" fill="none" xmlns="http://www.w3.org/2000/svg">
<defs><clipPath id="clip"><rect x="100" y="100" width="824" height="824" rx="185"/></clipPath>
<linearGradient id="bg" x1="512" y1="100" x2="512" y2="924" gradientUnits="userSpaceOnUse"><stop stop-color="{bg1}"/><stop offset="1" stop-color="{bg2}"/></linearGradient>
<filter id="sh" x="0" y="0" width="1024" height="1024" filterUnits="userSpaceOnUse"><feDropShadow dx="0" dy="28" stdDeviation="28" flood-color="#000" flood-opacity="0.45"/></filter></defs>
<g clip-path="url(#clip)"><rect width="1024" height="1024" fill="url(#bg)"/>{body}</g></svg>'''
BASE=(222,318,580,500,128); TOP=(296,226,432,432,100)
C={}
# 1 Classic: matte key in the app's greys, mint legend
C['1-classic']=wrap('#121B1A','#060B09',f'<g filter="url(#sh)">{key(BASE,TOP,"#050908","#18201F","#1F2626")}</g>{legend(MINT)}')
# 2 Homing bar: mint bar under the R, like the F/J bump and the app's selection indicator
C['2-homing']=wrap('#121B1A','#060B09',f'<g filter="url(#sh)">{key(BASE,TOP,"#050908","#18201F","#1F2626")}</g>{legend(MINT,cy=420,sc=0.46)}<rect x="462" y="590" width="100" height="22" rx="11" fill="{MINT}"/>')
# 3 Mint tile: charcoal key on accent-green background
C['3-mint-tile']=wrap('#26FF8D','#14D873',f'<g filter="url(#sh)">{key(BASE,TOP,"#030605","#141B1A","#1F2626")}</g>{legend(MINT)}')
# 4 Lit edge: mint keycap rim instead of glow (solid colour, no blur)
C['4-lit-edge']=wrap('#121B1A','#060B09',f'<g filter="url(#sh)">{key(BASE,TOP,"#0A6B3D",MINT,"#1F2626",n=6,curve=1)}{key((240,300,544,470,118),TOP,"#0B1110","#18201F","#1F2626")}</g>{legend(MINT)}')
# 5 Low profile: flatter Fluent-style key, bigger legend, mint stripe on front edge
LB=(200,250,624,560,130); LT=(224,216,576,540,118)
C['5-low-profile']=wrap('#121B1A','#060B09',f'<g filter="url(#sh)">{key(LB,LT,"#0A0F0E","#151C1B","#1F2626",n=12)}</g><rect x="330" y="786" width="364" height="14" rx="7" fill="{MINT}"/>{legend(MINT,cy=486,sc=0.62,w=92)}')
for k,s in C.items(): open(f'ruedi-{k}.svg','w').write(s)
def inner(s,dx,dy,sc,p):
    s=re.sub(r'id="([^"]+)"',lambda m:f'id="{p}{m.group(1)}"',s); s=re.sub(r'url\(#([^)]+)\)',lambda m:f'url(#{p}{m.group(1)})',s)
    s=re.sub(r'^<svg[^>]*>|</svg>\s*$','',s.strip()); return f'<g transform="translate({dx},{dy}) scale({sc})">{s}</g>'
names=['1 · Classic','2 · Homing bar','3 · Mint tile','4 · Lit edge','5 · Low profile']
out='<svg width="1500" height="1500" viewBox="0 0 1500 1500" xmlns="http://www.w3.org/2000/svg"><rect width="1500" height="1500" fill="#D9DEDD"/>'
pos=[(20,60),(510,60),(1000,60),(265,760),(755,760)]
for i,(k,s) in enumerate(C.items()):
    x,y=pos[i]
    out+=inner(s,x,y,480/1024,f'k{i}')+inner(s,x+150,y+470,64/1024,f's{i}')+inner(s,x+230,y+482,40/1024,f't{i}')+inner(s,x+285,y+490,24/1024,f'u{i}')
    out+=f'<text x="{x+240}" y="{y+600}" font-family="Helvetica" font-size="30" text-anchor="middle" fill="#1F2626">{names[i]}</text>'
open('sheet.svg','w').write(out+'</svg>')
