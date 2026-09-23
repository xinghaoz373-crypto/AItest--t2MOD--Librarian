---
name: warn-rebuild-after-mod-code-edit
enabled: true
event: file
tool_matcher: Edit|Write|MultiEdit
conditions:
  - field: file_path
    operator: regex_match
    pattern: t2[\\/]+T2Mod[\\/]+(?!bin[\\/]|obj[\\/]).*\.cs$
---

T2Mod has no hot reload - remember to build and deploy.

C# source under t2\T2Mod is being edited (Cards/, Relics/, Bootstrap/,
Patching/, ...). STS2 mods do not support hot reload, so changes only take
effect after: fully quit the game -> dotnet build -> copy DLL/JSON/PCK ->
restart the game. Returning to the main menu does NOT count as quitting;
the process still holds the files.

One command does all of it, and it verifies the game is actually closed first:

  py "C:/Users/Administrator/.claude/skills/deploy-t2mod/scripts/deploy.py"

Add --with-pck if anything under assets/ changed, so T2Mod.pck is rebuilt.
Skip this reminder if you are still writing code and not validating yet.
Details: skill deploy-t2mod.
