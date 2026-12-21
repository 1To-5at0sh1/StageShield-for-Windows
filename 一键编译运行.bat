@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo Building and launching StageShield for Windows...
dotnet run -c Release -- --open-settings
if errorlevel 1 (
    echo.
    echo [ERROR] Please install .NET 8 SDK from https://dotnet.microsoft.com/download/dotnet/8.0
    pause
)
