@echo off
setlocal
set "ROOT=%~dp0.."
set "EXE=%ROOT%\src\ShiftPlanner\bin\Release\net8.0-windows\ShiftPlanner.exe"

if not exist "%EXE%" (
    echo Prekladam ShiftPlanner ^(Release^)...
    dotnet build "%ROOT%\ShiftPlanner.sln" -c Release
    if errorlevel 1 (
        echo Preklad selhal.
        pause
        exit /b 1
    )
)

start "" "%EXE%"
