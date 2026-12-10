@echo off
rem ===== Sanya GuoBiao Mahjong v2.7 Android build =====
rem All logic is in build.ps1 (UTF-8 BOM) to avoid cmd codepage issues with Chinese paths.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
