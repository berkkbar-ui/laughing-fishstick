"""Stage a verified trio with gh, then publish it from a reviewed manifest on main.

The QA and source archives are staged by hand. The Windows archive is always the one that the Windows Kick Off
workflow built and tested from the target commit: the manifest records that run and the digest of its artifact."""
import hashlib, json, os, pathlib, re, subprocess, sys, tempfile, time, zipfile
from urllib.request import urlopen

Path = pathlib.Path
root = Path("releases")
manifest = root / "publish.json"
version = re.search(r'^config/version="([^"]+)"', Path('godot/project.godot').read_text(), re.M)[1]
if not re.fullmatch(r'\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?', version):
    raise ValueError("Invalid version")
tag = "v" + version
names = [f'FootballKickOff-{version}-{kind}.zip' for kind in ('QA','source','win64')]
win64 = names[2]
build = ".github/workflows/release.yml"
notes = root / (tag + ".md")
repo = os.environ.get("GITHUB_REPOSITORY", "berkkbar-ui/laughing-fishstick")

def run(*args, data=None):
    return subprocess.run(args, input=data, stdout=subprocess.PIPE, check=True).stdout

def api(path,*args,data=None):
    return run("gh","api",f"repos/{repo}/"+path,*args,data=data)

def check(file, expected=None):
    digest = hashlib.sha256(file.read_bytes()).hexdigest()
    if expected and (digest != expected['sha256'] or file.stat().st_size != expected['size']):
        raise ValueError("Digest mismatch for "+str(file))
    with zipfile.ZipFile(file) as z:
        if z.testzip() or not z.namelist():
            raise ValueError("Invalid ZIP")
    print(file.name,digest,flush=True)
    return digest

def ci_win64(run_id, target, directory):
    """Download the Windows ZIP from a successful CI build of the target commit."""
    r = json.loads(api(f"actions/runs/{run_id}"))
    if r["head_sha"] != target or r["conclusion"] != "success" or r["path"].split("@")[0] != build \
            or r["head_repository"]["full_name"] != repo:
        raise ValueError(f"Run {run_id} is not a successful Windows build of {target}")
    with tempfile.TemporaryDirectory(dir=directory) as temp:
        run("gh","run","download",str(run_id),"-R",repo,"-n",win64.removesuffix(".zip"),"-D",temp)
        return (Path(temp)/win64).replace(directory/win64)

def stage(directory):
    import base64
    target = run("git","rev-parse","HEAD").decode().strip()
    if json.loads(api("git/commits/"+target))["sha"] != target:
        raise ValueError("Push the tested commit first")
    runs = json.loads(api(f"actions/workflows/release.yml/runs?head_sha={target}&status=success&per_page=1"))["workflow_runs"]
    if not runs:
        raise ValueError(f"No successful Windows Kick Off run for {target}. Push it to main and wait for the build")
    run_id = runs[0]["id"]
    # A Windows ZIP already in the directory must be the CI build, not a local one.
    mine = check(directory/win64) if (directory/win64).exists() else None
    with tempfile.TemporaryDirectory(dir=directory) as temp:
        file = ci_win64(run_id, target, Path(temp))
        digest = check(file)
        if mine and mine != digest:
            raise ValueError(f"{directory/win64} is not the CI build from run {run_id}")
        windows = dict(name=win64, size=file.stat().st_size, sha256=digest, run=run_id)
        file.replace(directory/win64)
    assets = []
    for name in names:
        if name == win64:
            assets.append(windows)
            continue
        file = directory / name
        entry = dict(name=name, size=file.stat().st_size, sha256=check(file), parts=[])
        with file.open("rb") as f:
            while block := f.read(6480000):
                body=json.dumps(dict(content=base64.b64encode(block).decode(),encoding='base64')).encode()
                entry["parts"].append(json.loads(api("git/blobs","--input","-",data=body))["sha"])
        assets.append(entry)
    root.mkdir(exist_ok=True)
    manifest.write_text(json.dumps(dict(version=version,target=target,assets=assets),indent=2)+"\n")

def prepare():
    """Check everything a release needs and download its archives to dist. Changes nothing on GitHub."""
    spec = json.loads(manifest.read_text())
    target = spec["target"]
    if spec["version"] != version or not re.fullmatch("[a-f0-9]{40}",target):
        raise ValueError("Check manifest version and target")
    run("git","merge-base","--is-ancestor",target,"HEAD")
    # A separate publishing commit can change delivery metadata only.
    changed = run("git","diff","--name-only",target,"HEAD").decode().splitlines()
    for p in changed:
        if not (p.startswith(("releases/",".github/workflows/")) or p in ("README.md","tools/publish.py","tools/test_publish.py")):
            raise ValueError("Changes after tested build: "+p)
    if sorted(a["name"] for a in spec["assets"]) != names:
        raise ValueError("Expected Windows, source and QA ZIPs")
    body = notes.read_text(encoding="utf-8")
    for header in ("## Changelog","## Benchmarks","## Known limitations"):
        if header not in body:
            raise ValueError("Incomplete release notes")
    out=Path("dist")
    out.mkdir(exist_ok=True)
    for a in spec["assets"]:
        file = out/a['name']
        if a["name"] == win64:
            if "parts" in a or not isinstance(a.get("run"),int):
                raise ValueError("The Windows ZIP must come from a CI run, not from staged files")
            check(ci_win64(a["run"],target,out),a)
            continue
        with file.open("wb") as f:
            for sha in a["parts"]:
                if not re.fullmatch("[a-f0-9]{40}",sha):
                    raise ValueError("Bad staging identifier")
                block=api("git/blobs/"+sha,"-H","Accept: application/vnd.github.raw+json")
                f.write(block)
        check(file,a)
    # GitHub Actions can publish the current main commit with contents:write.
    # Its game files were checked against the tested target above.
    target = run("git","rev-parse","HEAD").decode().strip()
    refs=json.loads(api("git/matching-refs/tags/"+tag))
    if any(r["ref"]=="refs/tags/"+tag and r["object"]["sha"]!=target for r in refs):
        raise ValueError("Refusing to move an existing tag")
    return spec, target, out

def publish():
    spec, target, out = prepare()
    prerelease = "-" in version
    # gh creates a draft, uploads all assets and then publishes. Never replace older releases.
    run("gh","release","create",tag,"--target",target,"--title","Football Kick Off "+version,
        "--notes-file",str(notes),*(["--prerelease","--latest=false"] if prerelease else []),
        *(str(out/n) for n in names))
    release=json.loads(api("releases/tags/"+tag))
    if release["draft"] or release["prerelease"] != prerelease or json.loads(api("git/ref/tags/"+tag))["object"]["sha"]!=target:
        raise ValueError("Release or tag verification failed")
    print(release["html_url"])
    urls={a["name"]:a["browser_download_url"] for a in release["assets"]}
    for a in spec["assets"]:
        for attempt in range(4):
            try:
                with urlopen(urls[a["name"]],timeout=120) as stream:
                    file=out/a["name"]
                    file.write_bytes(stream.read())
                check(file,a)
                break
            except Exception:
                if attempt==3: raise
                time.sleep(5)

if __name__=="__main__":
    if sys.argv[1:]==["publish"]:
        publish()
    elif sys.argv[1:]==["check"]:
        prepare()
        print("Ready to publish "+tag+". Nothing was published.")
    elif len(sys.argv)==3 and sys.argv[1]=="stage":
        stage(Path(sys.argv[2]))
    else:
        sys.exit("Use stage DIRECTORY, check or publish")
