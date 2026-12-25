"""Packs the exports in build/windows, build/macos and build/linux for players: one archive per system in build/packages, each with the guide, the
credits and all licences. Run it where the game was exported, because it takes the licences of Godot, .NET and Epic's SDK from there."""
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
BUILD, OUT = ROOT / "build", ROOT / "build" / "packages"
VERSION = re.search(r'^config/version="([^"]+)"', (ROOT / "godot" / "project.godot").read_text(), re.M)[1]


def papers(folder):
    """What goes with the game on every system: returns the files by the name they get."""
    files = {"README.txt": ROOT / "docs" / "guide.md", "CREDITS.txt": ROOT / "CREDITS.txt", "CHANGELOG.txt": ROOT / "CHANGELOG.md"}
    godot = folder / "Godot.txt"
    subprocess.run([os.environ.get("GODOT", "godot"), "--headless", "--script", ROOT / "tools" / "licences.gd", "--", godot], check=True, stdout=subprocess.DEVNULL)
    files["licences/Godot.txt"] = godot
    files["licences/Barlow Condensed.txt"] = ROOT / "godot" / "fonts" / "OFL.txt"
    dotnet = pathlib.Path(shutil.which("dotnet")).resolve().parent
    files["licences/dotNET.txt"] = dotnet / "LICENSE.txt"
    files["licences/dotNET third parties.txt"] = dotnet / "ThirdPartyNotices.txt"
    if (BUILD / "eos").exists():
        notices = [p for p in sorted((BUILD / "eos" / "ThirdPartyNotices").rglob("*")) if p.is_file()]
        if not notices:
            sys.exit("FAIL Epic's SDK is here without the licences that have to go with it")
        files.update({f"licences/Epic Online Services/{p.name}": p for p in notices})
    return files


def main():
    shutil.rmtree(OUT, ignore_errors=True)
    OUT.mkdir(parents=True)
    with tempfile.TemporaryDirectory() as folder:
        extra = papers(pathlib.Path(folder))
        name = f"FootballKickOff-{VERSION}"
        game = sorted(p for p in (BUILD / "windows").rglob("*") if p.is_file())
        with zipfile.ZipFile(OUT / f"{name}-windows.zip", "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for file in game:
                z.write(file, f"Football Kick Off/{file.relative_to(BUILD / 'windows').as_posix()}")
            for title, file in extra.items():
                z.write(file, f"Football Kick Off/{title}")
        # Godot has packed and signed the app already: nothing inside it may change.
        shutil.copy(BUILD / "macos" / "FootballKickOff.zip", OUT / f"{name}-macos.zip")
        with zipfile.ZipFile(OUT / f"{name}-macos.zip", "a", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for title, file in extra.items():
                z.write(file, title)
        with tarfile.open(OUT / f"{name}-linux.tar.gz", "w:gz", compresslevel=9) as t:
            for file in sorted(p for p in (BUILD / "linux").rglob("*") if p.is_file()):
                t.add(file, f"Football Kick Off/{file.relative_to(BUILD / 'linux').as_posix()}")
            for title, file in extra.items():
                t.add(file, f"Football Kick Off/{title}")
    for file in sorted(OUT.iterdir()):
        print(f"{file.name}  {file.stat().st_size / 1e6:.0f} MB")


main()
