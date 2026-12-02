@echo off
chcp 65001 >nul
title Instalador Facil - LSPDFR Espanol Realista
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Instalar-LSPDFR-Espanol-Realista.ps1" %*
echo.
pause
