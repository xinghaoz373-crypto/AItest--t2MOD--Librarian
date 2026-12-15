"""Bundle the two independent releases. Only explicitly listed files are shipped."""
import argparse
import hashlib
import json
import tempfile
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

ROOT = Path(__file__).resolve().parents[1]
PROJECTS = {"T2Mod": ROOT, "RuinaEmotion": ROOT / "RuinaEmotion"}


def release(project):
    return project / "bin/Release/net9.0"


def build_archive(mod, project, out):
    binary = release(project)
    manifest = binary / f"{mod}.json"
    source = project / manifest.name
    data = json.loads(manifest.read_text(encoding="utf-8"))
    if source.read_bytes() != manifest.read_bytes() or data["id"] != mod or data["extra_dlls"] != ["RuinaPages.dll"]:
        raise ValueError(f"{mod} 清单不匹配，请重新构建 Release")
    files = [binary / f"{mod}.dll", binary / "RuinaPages.dll", manifest, project / f"{mod}.pck",
             ROOT / "LICENSE", ROOT / "NOTICE.md", project / "README.md"]
    target = out / f"{mod}-{data['version']}.zip"
    with tempfile.TemporaryDirectory(dir=out) as tmp:
        path = Path(tmp) / target.name
        with ZipFile(path, "w", compression=ZIP_DEFLATED, compresslevel=6) as archive:
            for item in files:
                archive.write(item, f"{mod}/{item.name}")
            if mod == "T2Mod":
                archive.write(ROOT / "RuinaEmotion/README.md", f"{mod}/RuinaEmotion/README.md")
            guide = "T2Mod/RuinaEmotion/PAGES.md" if mod == "T2Mod" else "RuinaEmotion/PAGES.md"
            archive.write(ROOT / "RuinaEmotion/PAGES.md", guide)
        with ZipFile(path) as archive:
            if archive.testzip() is not None:
                raise ValueError("压缩包校验失败")
        path.replace(target)
    print(target.name, target.stat().st_size, hashlib.sha256(target.read_bytes()).hexdigest())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(exist_ok=True, parents=True)
    libraries = {(release(p) / "RuinaPages.dll").read_bytes() for p in PROJECTS.values()}
    if len(libraries) != 1:
        raise ValueError("两个项目引用的 RuinaPages.dll 不一致，请重新构建")
    for mod, project in PROJECTS.items():
        build_archive(mod, project, args.output)


if __name__ == "__main__":
    main()
