@echo off
title Chat Ticker Server - keep this window open while streaming
rem Serves the folder this .bat file is in, so keep it next to chat-ticker.html
cd /d "%~dp0"

if not exist "chat-ticker.html" (
  echo.
  echo  chat-ticker.html isn't in this folder.
  echo  Move this .bat file into the same folder as chat-ticker.html and run it again.
  echo.
  pause
  exit /b
)

echo.
echo  Chat ticker is being served at:
echo    http://127.0.0.1:8787/chat-ticker.html
echo.
echo  Paste that link into TikTok LIVE Studio (Add source ^> Link).
echo  Keep this window open while you're live. Close it when you're done.
echo.

where python >nul 2>nul && (python -m http.server 8787 --bind 127.0.0.1 & goto end)
where py >nul 2>nul && (py -m http.server 8787 --bind 127.0.0.1 & goto end)

echo  Python wasn't found on this PC, so the server can't start.
echo  Install it from https://www.python.org/downloads/ and tick
echo  "Add python.exe to PATH" during setup, then run this file again.

:end
pause