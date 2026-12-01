# Ruedi app icon generator: Lit-edge keycap, JetBrains Mono Italic ExtraBold "R", no glow.
import subprocess,re,sys,os
exec(open('base.py').read().split("C={}")[0])
# The JetBrains Mono Italic variable font; set JETBRAINS_MONO_ITALIC if it is not in ~/Library/Fonts.
JBI=os.environ.get("JETBRAINS_MONO_ITALIC") or os.path.expanduser("~/Library/Fonts/JetBrainsMono-Italic[wght].ttf")
bb,D=subprocess.run(['./glyph',JBI,'800','R'],capture_output=True,text=True).stdout.strip().split('|'); gx,gy,gw,gh=map(float,bb.split())
def leg(col,cx=512,cy=442,h=250):
    s=h/gh; return f'<path d="{D}" fill="{col}" transform="translate({cx-(gx+gw/2)*s:.1f} {cy-(gy+gh/2)*s:.1f}) scale({s:.4f})"/>'
INNER=(240,300,544,470,118)
THEMES={
 'dark': dict(bg=('#121B1A','#060B09'), edge=('#0A6B3D',MINT), skirt=('#0B1110','#18201F'), top='#1F2626', legend=MINT, shadow=0.45),
 'light':dict(bg=('#F4F7F6','#DDE4E2'), edge=('#0C8A4A','#1FE07F'), skirt=('#C9D2D0','#E6ECEA'), top='#FBFCFC', legend='#0E9F55', shadow=0.18),
}
def icon(t):
    s=wrap(*t['bg'],f'<g filter="url(#sh)">{key(BASE,TOP,*t["edge"],t["top"],n=6,curve=1)}{key(INNER,TOP,*t["skirt"],t["top"])}</g>{leg(t["legend"])}')
    return s.replace('flood-opacity="0.45"',f'flood-opacity="{t["shadow"]}"')
for name,t in THEMES.items(): open(f'ruedi-icon-{name}.svg','w').write(icon(t))

# Tile-free versions: just the keycap on a transparent canvas, scaled up to fill the icon.
def icon_transparent(t):
    k=f'{key(BASE,TOP,*t["edge"],t["top"],n=6,curve=1)}{key(INNER,TOP,*t["skirt"],t["top"])}{leg(t["legend"])}'
    # key spans x 222–802, y 226–818 → scale to ~92% of the canvas, centred
    return f'''<svg width="1024" height="1024" viewBox="0 0 1024 1024" fill="none" xmlns="http://www.w3.org/2000/svg">
<defs><filter id="sh" x="0" y="0" width="1024" height="1024" filterUnits="userSpaceOnUse"><feDropShadow dx="0" dy="10" stdDeviation="12" flood-color="#000" flood-opacity="{t["shadow"]*0.6:.2f}"/></filter></defs>
<g filter="url(#sh)"><g transform="translate(512 500) scale(1.56) translate(-512 -522)">{k}</g></g>
</svg>'''
for name,t in THEMES.items(): open(f'ruedi-icon-{name}-transparent.svg','w').write(icon_transparent(t))
