@echo off
rem Install or reinstall Site Constructor. Arguments go to install.ps1, e.g.: install.cmd -Port 80 -AutoUpdate
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
