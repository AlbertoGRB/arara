@echo off
rem Abre o instalador do VB-Cable ao lado (instalar-vb-cable.ps1), sem mudar nenhuma configuracao do Windows.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0instalar-vb-cable.ps1"
echo.
pause
