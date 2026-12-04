#!/bin/sh
# Renders an HTML page in headless Chrome: render.sh page.html out.png W H [transparent]
CH="/c/Program Files/Google/Chrome/Application/chrome.exe"
D="$(cd "$(dirname "$0")" && pwd)"
BG=""; [ "$5" = "transparent" ] && BG="--default-background-color=00000000"
"$CH" --headless=new --disable-gpu --allow-file-access-from-files --hide-scrollbars $BG --window-size=$3,$4 --virtual-time-budget=3000 --screenshot="$(cygpath -w "$D/$2")" "file:///$(cygpath -m "$D")/$1" >/dev/null 2>&1
"$CH" --headless=new --disable-gpu --allow-file-access-from-files --virtual-time-budget=3000 --dump-dom "file:///$(cygpath -m "$D")/$1" 2>/dev/null | grep -o '<pre id="nodes">.*</pre>'
