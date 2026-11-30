#!/usr/bin/env bash
set -euo pipefail

export DISPLAY=:99
export XDG_RUNTIME_DIR="/tmp/runtime-antigravity"
mkdir -p "$XDG_RUNTIME_DIR"
chmod 700 "$XDG_RUNTIME_DIR"

WEB_ROOT="/home/antigravity/OkulTorenStudio/build/novnc_web"
rm -rf "$WEB_ROOT"
mkdir -p "$WEB_ROOT"
cp -rs /usr/share/novnc/* "$WEB_ROOT/" 2>/dev/null || true

cat > "$WEB_ROOT/index.html" <<'EOF'
<!DOCTYPE html>
<html lang="tr">
<head>
  <meta charset="utf-8" />
  <title>OkulTorenStudio — Canlı Masaüstü Önizlemesi</title>
  <meta http-equiv="refresh" content="0; url=vnc.html?autoconnect=true&resize=scale&reconnect=true" />
  <style>
    body { margin: 0; background: #0f172a; color: #f8fafc; font-family: sans-serif; display: flex; align-items: center; justify-content: center; height: 100vh; }
    a { color: #38bdf8; }
  </style>
</head>
<body>
  <p>OkulTorenStudio bağlanıyor... <a href="vnc.html?autoconnect=true&resize=scale&reconnect=true">Tıklayın</a></p>
</body>
</html>
EOF

# Clean up any stale processes on :99 or 5900/6080
pkill -f "Xvfb :99" 2>/dev/null || true
pkill -f "x11vnc.*:99" 2>/dev/null || true
pkill -f "websockify.*6080" 2>/dev/null || true
sleep 0.5

# 1. Start virtual 1600x940 24-bit X11 screen
Xvfb :99 -screen 0 1600x940x24 -ac +extension GLX +render -noreset &
XVFB_PID=$!
sleep 0.8

# 2. Start lightweight window manager so dialogs and dual Presenter/Presentation windows can be moved/resized
openbox &
sleep 0.5

# 3. Launch OkulTorenStudio (auto-restart loop so closing the window doesn't leave an empty screen)
(
  while true; do
    /home/antigravity/OkulTorenStudio/build/OkulTorenStudio || true
    sleep 1
  done
) &

# 4. Start x11vnc on :99 without password on localhost:5900
x11vnc -display :99 -forever -shared -nopw -listen localhost -rfbport 5900 -xkb -ncache 0 -quiet &
sleep 0.5

# 5. Run websockify/noVNC in foreground on 0.0.0.0:6080 so daemon supervisor keeps the whole session alive
exec websockify --web="$WEB_ROOT" 6080 localhost:5900
