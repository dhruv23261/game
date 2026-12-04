#!/bin/sh
# Renders build.html in headless Chrome and writes its sprites to out/ (then copy to Resources/UI/MenuHD).
CH="/c/Program Files/Google/Chrome/Application/chrome.exe"
D="$(cd "$(dirname "$0")" && pwd)"
"$CH" --headless=new --disable-gpu --allow-file-access-from-files --virtual-time-budget=60000 --timeout=120000 --dump-dom "file:///$(cygpath -m "$D")/build.html" 2>/dev/null > "$D/out_dom.html"
node "$D/write.js" "$D/out_dom.html" "$D/out"
rm -f "$D/out_dom.html"
