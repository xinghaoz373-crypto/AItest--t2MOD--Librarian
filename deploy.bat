@echo off
setlocal

rem Ask MSBuild where the game is instead of hardcoding it here. T2Mod.csproj
rem already resolves the path (including non-default Steam libraries like
rem D:\SteamLibrary), so this keeps both in sync with a single source of truth.
rem Override with:  set STEAM_COMMON_DIR=...   before running this script.
for /f "usebackq tokens=*" %%i in (`dotnet msbuild T2Mod.csproj -getProperty:SteamCommonDir -nologo`) do set "GAME=%%i"

if not defined GAME (
    echo Could not resolve the Slay the Spire 2 install directory.
    echo Set STEAM_COMMON_DIR and retry, e.g.
    echo   set STEAM_COMMON_DIR=E:\SteamLibrary\steamapps\common\Slay the Spire 2
    pause
    exit /b 1
)

set "MODDIR=%GAME%\Mods\T2Mod"

dotnet build -c Debug
if %errorlevel% neq 0 (
    echo BUILD FAILED
    pause
    exit /b 1
)

if not exist "%MODDIR%" mkdir "%MODDIR%"
copy /Y "bin\Debug\net9.0\RuinaPages.dll" "%MODDIR%\" >nul
copy /Y "bin\Debug\net9.0\T2Mod.dll"  "%MODDIR%\" >nul
copy /Y "bin\Debug\net9.0\T2Mod.json" "%MODDIR%\" >nul
copy /Y "T2Mod.pck"                   "%MODDIR%\" >nul

echo.
echo Deploy done -^> %MODDIR%
echo Restart the game (returning to the main menu does NOT reload mods).
