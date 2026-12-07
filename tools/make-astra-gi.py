"""Windows twin of tools/make-astra-gi.sh: lay out astra-gi.zip, the one file Astra installs.

The foundation's own zip as tools/fetch.ps1 unpacked it (BepInEx, Doorstop's winhttp.dll and
doorstop_config.ini, the foundation in BepInEx/plugins/Astra/, their licences), plus this plugin in
BepInEx/plugins/AstraValheimFriend/, this repository's astra-gi.toml and its LICENSE.

The zip entry names use '/' on every platform (Python's zipfile writes the spec's separator; Windows'
Compress-Archive may write '\\', which the launcher does not read).

Usage: powershell -File tools/fetch.ps1; dotnet build -c Release; python tools/make-astra-gi.py
"""

import os
import pathlib
import re
import shutil
import sys
import tempfile
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
NAME = "AstraValheimFriend"


def main() -> int:
    csproj = next(ROOT.glob("*.csproj"))
    text = csproj.read_text(encoding="utf-8")
    tfm = re.search(r"<TargetFramework>(.*?)</TargetFramework>", text).group(1)
    build = ROOT / "bin" / "Release" / tfm
    foundation = ROOT / "foundation" / "unpacked"

    needed = [
        foundation / "BepInEx" / "plugins" / "Astra" / "Astra.Unity.dll",
        build / f"{NAME}.dll",
        build / "astra-item.json",
        ROOT / "astra" / "context.json",
        ROOT / "astra" / "SKILL.md",
        ROOT / "astra-gi.toml",
        ROOT / "LICENSE",
    ]
    for need in needed:
        if not need.exists():
            print(f"make-astra-gi.py: missing {need}: run tools/fetch.ps1 and 'dotnet build -c Release' first", file=sys.stderr)
            return 1

    out = pathlib.Path(tempfile.mkdtemp())
    try:
        shutil.copytree(foundation, out, dirs_exist_ok=True)
        (out / "astra-gi.toml").unlink(missing_ok=True)  # the foundation's own manifest: ours replaces it
        plugin = out / "BepInEx" / "plugins" / NAME
        plugin.mkdir(parents=True, exist_ok=True)
        shutil.copy2(build / f"{NAME}.dll", plugin)
        shutil.copy2(build / "astra-item.json", plugin)
        (out / "licenses").mkdir(exist_ok=True)
        shutil.copy2(ROOT / "LICENSE", out / "licenses" / f"{NAME}-LICENSE.txt")
        shutil.copy2(ROOT / "astra-gi.toml", out / "astra-gi.toml")
        # Astra Link's schemas and skill, which [integration.link] names: the catalogue's probe
        # refuses a release whose manifest names a file its zip does not carry.
        shutil.copytree(ROOT / "astra", out / "astra", dirs_exist_ok=True)

        target = ROOT / "astra-gi.zip"
        target.unlink(missing_ok=True)
        count = 0
        with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
            for dirpath, _, filenames in os.walk(out):
                for fn in sorted(filenames):
                    full = pathlib.Path(dirpath) / fn
                    arc = full.relative_to(out).as_posix()
                    z.write(full, arc)
                    count += 1
        print(f"wrote {target} ({count} files)")
        return 0
    finally:
        shutil.rmtree(out, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
