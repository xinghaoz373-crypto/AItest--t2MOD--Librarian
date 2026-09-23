---
name: block-ilspy-output-into-mod-tree
enabled: true
event: bash
tool_matcher: Bash
action: block
conditions:
  - field: command
    operator: regex_match
    pattern: ilspycmd|decompile_sts2\.py
  - field: command
    operator: regex_match
    pattern: --output(dir)?[= ]+[^ ]*t2[\\/]+T2Mod
---

BLOCKED: decompiler output must not land inside the T2Mod project tree.

T2Mod.csproj declares no <Compile> items and no EnableDefaultCompileItems, so
the SDK default glob **/*.cs applies. Any decompiled .cs that lands in the
project tree gets compiled into T2Mod.dll, and the next `dotnet build` fails
with hundreds of errors (863 in a previous incident), with a root cause that
is hard to spot.

Send decompiler output outside the project tree. The bundled script already
defaults to %TEMP%\sts2-ilspy-reference\sts2 - do not override that with a
path inside the project:

  py "C:/Users/Administrator/.claude/skills/sts2-ilspy-reference/scripts/decompile_sts2.py" \
    --dll "D:/SteamLibrary/steamapps/common/Slay the Spire 2/Mods/BaseLib/BaseLib.dll" \
    --output "C:/Users/Administrator/AppData/Local/Temp/baselib-ref" --force

If decompiled sources already landed in the tree, delete those .cs files
(deleting obj/ alone is not enough) before building again.
Details: skill sts2-ilspy-reference.
