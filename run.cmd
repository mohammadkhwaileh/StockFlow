@echo off
setlocal
cd /d "%~dp0Api"
title StockFlow - Local portfolio
echo Starting StockFlow at http://127.0.0.1:5211
echo Leave this window open. Press Ctrl+C to stop.
dotnet run --no-launch-profile --urls http://127.0.0.1:5211
if errorlevel 1 pause
