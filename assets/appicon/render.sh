#!/bin/bash
# Renders <theme>/ruedi-icon.svg to transparent PNGs (16–1024px) and a multi-size .ico, using headless Chrome.
set -e
cd "$(dirname "$0")"
CHROME="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
TMP=$(mktemp -d)
for v in dark light dark-transparent light-transparent; do
  rm -rf "$v/png" && mkdir -p "$v/png"
  cp "$v/ruedi-icon.svg" "$TMP/$v.svg"
  printf '<html><body style="margin:0;background:transparent"><img src="%s.svg" width="1024" height="1024" style="display:block"></body></html>' "$v" > "$TMP/$v.html"
  "$CHROME" --headless=new --disable-gpu --hide-scrollbars --default-background-color=00000000 --window-size=1024,1024 \
    --user-data-dir="$TMP/profile" --screenshot="$PWD/$v/png/ruedi-1024.png" "file://$TMP/$v.html" >/dev/null 2>&1
  for s in 16 20 24 30 32 36 40 48 60 64 72 80 96 128 256 512; do sips -z $s $s "$v/png/ruedi-1024.png" --out "$v/png/ruedi-$s.png" >/dev/null; done
  python3 - "$v" <<'PY'
import struct,sys
v=sys.argv[1]; sizes=[16,20,24,30,32,36,40,48,60,64,72,80,96,256]
imgs=[open(f'{v}/png/ruedi-{s}.png','rb').read() for s in sizes]
off=6+16*len(sizes); ent=b''
for s,d in zip(sizes,imgs): ent+=struct.pack('<BBBBHHII',s%256,s%256,0,0,1,32,len(d),off); off+=len(d)
open(f'{v}/ruedi.ico','wb').write(struct.pack('<HHH',0,1,len(sizes))+ent+b''.join(imgs))
PY
done
rm -rf "$TMP"
