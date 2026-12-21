@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0unregister.ps1"
if errorlevel 1 (
  echo.
  echo Unregistration failed. Run this file as administrator, or check the error above.
  pause
)
