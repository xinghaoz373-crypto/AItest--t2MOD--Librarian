@echo off
dotnet build -c Debug
if %errorlevel% neq 0 (
    echo BUILD FAILED
    pause
    exit /b 1
)
copy /Y "bin\Debug\net9.0\T2Mod.dll" "D:\SteamLibrary\steamapps\common\Slay the Spire 2\Mods\T2Mod\"
copy /Y "bin\Debug\net9.0\T2Mod.json" "D:\SteamLibrary\steamapps\common\Slay the Spire 2\Mods\T2Mod\"
copy /Y "T2Mod.pck" "D:\SteamLibrary\steamapps\common\Slay the Spire 2\Mods\T2Mod\"
echo Deploy done. Restart the game.
