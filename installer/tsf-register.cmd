@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0register.ps1"
if errorlevel 1 (
  echo.
  echo Registration failed. Run this file as administrator, or check the error above.
  pause
)
