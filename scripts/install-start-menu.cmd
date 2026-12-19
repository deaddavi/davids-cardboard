@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install-start-menu.ps1" %*
if errorlevel 1 pause
