"""Downloads what the asset scripts read into build/sources: about 600 MB, once.

    python sources.py

Git sources are pinned to a commit and the archive to its SHA-256. Licences are listed in CREDITS.txt.
"""
import hashlib
import io
import shutil
import sys
import tarfile
import urllib.request
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MPFB = "30c159e4632ce72a6c0c6ec9650987cf432608cc"
ICT = "da5f95a607f5e6b37755b38d3385d7f2853732e5"
THREE = "0fe7e6bb91025073059da5e532e569a2e0f377a0"
CMU = "09a07f54f3bbb58797325f009282d0b2048a2871"
PACK = ("https://github.com/Makehuman-2/MH2_Asset_Repository_CCO/releases/download/CC0/legacy-mh_system_CC0.zip",
        "d38970b0a2a06dbcb2d3f55aa3d673c45bc88e7bd1f4afa0368a0782938d55bc")
TAKES = ("02_03 02_04 09_01 10_01 10_02 10_03 10_05 10_06 11_01 35_01 35_22 74_04 74_05 75_09 78_12 78_13 78_29 79_69 82_12 87_03 90_18 "
         "104_37 104_48 118_20 "
         "127_05 127_07 127_15 127_17 127_23 139_16 140_09 141_33 143_02").split()


def fetch(url):
    print(url)
    with urllib.request.urlopen(url) as answer:
        return answer.read()


def fill(folder, write):
    """Runs write on a temporary folder, so that a broken download never looks like a finished one."""
    if folder.exists():
        return
    part = folder.with_name(folder.name + ".part")
    shutil.rmtree(part, ignore_errors=True)
    part.mkdir(parents=True)
    write(part)
    part.rename(folder)


def body(folder):
    """MPFB's base mesh, morph targets and weights."""
    inside = f"mpfb2-{MPFB}/src/mpfb/data/"
    with tarfile.open(fileobj=io.BytesIO(fetch(f"https://codeload.github.com/makehumancommunity/mpfb2/tar.gz/{MPFB}"))) as tar:
        for member in tar.getmembers():
            if member.isfile() and member.name.startswith(inside):
                member.name = member.name[len(inside):]
                tar.extract(member, folder, filter="data")


def scans(folder):
    """ICT-FaceKit: the statistical model of scanned heads."""
    inside = f"ICT-FaceKit-{ICT}/FaceXModel/"
    with tarfile.open(fileobj=io.BytesIO(fetch(f"https://codeload.github.com/USC-ICT/ICT-FaceKit/tar.gz/{ICT}"))) as tar:
        for member in tar.getmembers():
            if member.isfile() and member.name.startswith(inside):
                member.name = member.name[len(inside):]
                tar.extract(member, folder, filter="data")


def pack(folder):
    """MakeHuman's own skins, eyes, hair and clothes."""
    data = fetch(PACK[0])
    if hashlib.sha256(data).hexdigest() != PACK[1]:
        sys.exit("The MakeHuman pack is not the expected file")
    zipfile.ZipFile(io.BytesIO(data)).extractall(folder)


def man(folder):
    """Lee Perry-Smith's scan of a head, as the three.js project carries it."""
    for name in ("LeePerrySmith.glb", "LeePerrySmith_License.txt", "Map-COL.jpg", "Infinite-Level_02_Disp_NoSmoothUV-4096.jpg"):
        (folder / name).write_bytes(fetch(f"https://raw.githubusercontent.com/mrdoob/three.js/{THREE}/examples/models/gltf/LeePerrySmith/{name}"))


def takes(folder):
    """The motion capture that moves.py cuts its clips from."""
    for take in TAKES:
        subject = int(take.split("_")[0])
        url = f"https://raw.githubusercontent.com/una-dinosauria/cmu-mocap/{CMU}/data/{subject:03d}/{take}.bvh"
        (folder / f"{take}.bvh").write_bytes(fetch(url))


if __name__ == "__main__":
    home = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "build" / "sources"
    fill(home / "mpfb", body)
    fill(home / "makehuman", pack)
    fill(home / "ict", scans)
    fill(home / "scan", man)
    fill(home / "cmu", takes)
