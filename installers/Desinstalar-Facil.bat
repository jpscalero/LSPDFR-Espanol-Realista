@echo off
chcp 65001 >nul
title Desinstalar y Restaurar - LSPDFR Espanol Realista
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Desinstalar-y-Restaurar.ps1" %*
echo.
pause
