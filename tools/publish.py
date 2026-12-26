"""Publishes the game: checks the packages in build/packages, which the workflow Build made from COMMIT and tested, and releases them in the
public repository $RELEASES_REPO. If that is another one than that of the source, it brings its front page up to date as well.

publish.py                   only checks that the token can write to that repository
publish.py COMMIT            only checks
publish.py COMMIT --publish  publishes

The gh command line must be signed in with a token that can write to that repository."""
import base64
import hashlib
import json
import os
import pathlib
import re
import subprocess
import sys
import tarfile
import time
import urllib.request
import zipfile

ROOT = pathlib.Path.cwd()
PACKAGES = ROOT / "build" / "packages"
VERSION = re.search(r'^config/version="([^"]+)"', (ROOT / "godot" / "project.godot").read_text(), re.M)[1]
TAG = "v" + VERSION
NOTES = ROOT / "releases" / f"{TAG}.md"
# What a package must hold, and Epic's library, without which there is no online play.
NEEDED = {
    f"FootballKickOff-{VERSION}-windows.zip": ("FootballKickOff.exe", "FootballKickOff.pck", "EOSSDK-Win64-Shipping.dll"),
    f"FootballKickOff-{VERSION}-macos.zip": ("Info.plist", "Football Kick Off.pck", "libEOSSDK-Mac-Shipping.dylib"),
    f"FootballKickOff-{VERSION}-linux.tar.gz": ("FootballKickOff.x86_64", "FootballKickOff.pck", "libEOSSDK-Linux-Shipping.so"),
}
PAPERS = ("README.txt", "CREDITS.txt", "Godot.txt", "dotNET.txt")
# These may change after the tested build, because no player ever gets them.
HARMLESS = ("releases/", ".github/", "tools/publish.py", "tools/test_publish.py", "README.md", "AGENTS.md", "PROGRESS.md")


def run(*args):
    return subprocess.run(args, stdout=subprocess.PIPE, check=True, text=True).stdout


def digest(data):
    return hashlib.sha256(data).hexdigest()


def check(commit):
    """Returns the packages with their digests."""
    run("git", "merge-base", "--is-ancestor", commit, "HEAD")
    changed = [p for p in run("git", "diff", "--name-only", commit, "HEAD").splitlines() if not p.startswith(HARMLESS)]
    if changed:
        sys.exit("FAIL changed since the tested build: " + ", ".join(changed))
    text = NOTES.read_text(encoding="utf-8")
    for header in ("## What is new", "## Never tried", "## Known limits"):
        if header not in text:
            sys.exit(f"FAIL {NOTES.name} has no section {header!r}")
    found = sorted(p.name for p in PACKAGES.iterdir())
    if found != sorted(NEEDED):
        sys.exit(f"FAIL expected {sorted(NEEDED)}, found {found}")
    sums = {}
    for name, needed in NEEDED.items():
        file = PACKAGES / name
        if name.endswith(".zip"):
            with zipfile.ZipFile(file) as z:
                if z.testzip():
                    sys.exit(f"FAIL {name} is damaged")
                inside = z.namelist()
        else:
            with tarfile.open(file) as t:
                inside = t.getnames()
        have = {pathlib.PurePosixPath(p).name for p in inside}
        missing = [n for n in needed + PAPERS if n not in have]
        if missing:
            sys.exit(f"FAIL {name} lacks {', '.join(missing)}")
        sums[name] = digest(file.read_bytes())
        print(f"PASS {name}  {file.stat().st_size / 1e6:.0f} MB  {sums[name]}")
    return sums


def reach(repo):
    """Whether the token can write there, asked without writing anything: a README that claims to follow a version that never was is refused as a
    conflict (409) to whoever may write one, and with 403 or 404 to everybody else. A new tag without a name is no such question: GitHub calls it
    incomplete (422) before it looks at the token, and on 26 December 2026 that let a token pass that could only read."""
    if json.loads(run("gh", "api", f"repos/{repo}"))["private"]:
        sys.exit("FAIL the repository for releases is private")
    first = subprocess.run(["gh", "api", f"repos/{repo}/commits?per_page=1"], capture_output=True, text=True)
    if first.returncode:
        sys.exit(f"FAIL the repository for releases has no commit yet, and a release needs one: {first.stderr.strip()}")
    body = dict(message="Nothing", content="", sha="0" * 40)
    answer = subprocess.run(["gh", "api", "-X", "PUT", f"repos/{repo}/contents/README.md", "--input", "-"], input=json.dumps(body), capture_output=True, text=True).stderr
    if "HTTP 409" not in answer:
        sys.exit(f"FAIL the token cannot write to the repository for releases: {answer.strip()}")
    print("PASS the token can write to the repository for releases, which is public. Nothing was written.")


def front(repo):
    """The public repository holds nothing but a README, its picture and the credits."""
    for name, file in (("README.md", "releases/README.md"), ("match.jpg", "docs/match.jpg"), ("CREDITS.txt", "CREDITS.txt")):
        data = (ROOT / file).read_bytes()
        there = subprocess.run(["gh", "api", f"repos/{repo}/contents/{name}", "--jq", ".sha"], capture_output=True, text=True)
        blob = hashlib.sha1(b"blob %d\0" % len(data) + data).hexdigest()
        if there.returncode == 0 and there.stdout.strip() == blob:
            continue
        body = dict(message=f"{name} for {TAG}", content=base64.b64encode(data).decode())
        if there.returncode == 0:
            body["sha"] = there.stdout.strip()
        subprocess.run(["gh", "api", "-X", "PUT", f"repos/{repo}/contents/{name}", "--input", "-"], input=json.dumps(body), text=True, check=True, stdout=subprocess.DEVNULL)
        print(f"PASS {name} is up to date")


def publish(repo, sums):
    # Tags of published versions never move, and nothing is ever replaced.
    if any(r["ref"] == f"refs/tags/{TAG}" for r in json.loads(run("gh", "api", f"repos/{repo}/git/matching-refs/tags/{TAG}"))):
        sys.exit(f"FAIL {TAG} is published already")
    # Beside the source the front page is that of the source. The tag marks the newest commit of main, which holds the tested game (see check): the
    # workflow's own token may not mark an older one whose workflows were different.
    if repo != os.environ.get("GITHUB_REPOSITORY"):
        front(repo)
    listing = PACKAGES / "SHA256SUMS.txt"
    listing.write_text("".join(f"{sha}  {name}\n" for name, sha in sums.items()))
    # gh makes a draft, uploads everything and only then publishes it.
    beta = VERSION.startswith("0.")
    run("gh", "release", "create", TAG, "-R", repo, "--title", f"Football Kick Off {VERSION}" + (" beta" if beta else ""), "--notes-file", str(NOTES),
        *(["--prerelease"] if beta else []), *(str(PACKAGES / name) for name in sums), str(listing))
    release = json.loads(run("gh", "api", f"repos/{repo}/releases/tags/{TAG}"))
    print(release["html_url"])
    urls = {a["name"]: a["browser_download_url"] for a in release["assets"]}
    for name, sha in sums.items():
        # GitHub can take a few seconds until everybody sees a new release. After four attempts it is a failure.
        for attempt in range(4):
            try:
                with urllib.request.urlopen(urls[name], timeout=300) as stream:
                    if digest(stream.read()) != sha:
                        sys.exit(f"FAIL {name} came back changed")
                print(f"PASS anybody can download {name}")
                break
            except OSError:
                if attempt == 3:
                    raise
                time.sleep(5)


if __name__ == "__main__":
    if len(sys.argv) > 3 or sys.argv[2:] not in ([], ["--publish"]):
        sys.exit(__doc__)
    reach(os.environ["RELEASES_REPO"])
    if len(sys.argv) == 1:
        sys.exit()
    ready = check(sys.argv[1])
    if sys.argv[2:]:
        publish(os.environ["RELEASES_REPO"], ready)
    else:
        print(f"Ready to publish {TAG}. Nothing was published.")
