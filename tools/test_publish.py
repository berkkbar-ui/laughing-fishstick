"""Tests for publish.py against a fake gh in a temporary repository. Nothing here can reach GitHub."""
import hashlib, io, json, os, pathlib, stat, subprocess, sys, tempfile, unittest, zipfile

Path = pathlib.Path
here = Path(__file__).resolve().parent
W, Q, S = (f"FootballKickOff-1.2.3-{k}.zip" for k in ("win64", "QA", "source"))

# Serves the few endpoints publish.py uses from files in $FAKE and records anything that would change GitHub.
GH = r'''
import hashlib, json, os, pathlib, sys, zipfile
fake, a = pathlib.Path(os.environ["FAKE"]), sys.argv[1:]
state = json.loads((fake/"state.json").read_text())
out = lambda v: sys.stdout.write(json.dumps(v))
if a[:2] == ["run", "download"]:
    assert a[2] == str(state["run"]["id"]) and a[a.index("-n")+1] == "FootballKickOff-1.2.3-win64"
    (pathlib.Path(a[a.index("-D")+1])/"FootballKickOff-1.2.3-win64.zip").write_bytes((fake/"ci.zip").read_bytes())
elif a[:2] == ["release", "create"]:
    assert a[a.index("--target")+1] == state["head"]
    for f in a[-3:]: (fake/"released"/pathlib.Path(f).name).write_bytes(pathlib.Path(f).read_bytes())
elif a[0] == "api":
    path = a[1].split("/", 3)[3]
    if path.startswith("git/commits/"): out({"sha": path[12:]})
    elif path.startswith("actions/workflows/release.yml/runs?"):
        r = state["run"]
        out({"workflow_runs": [r] if "head_sha="+r["head_sha"] in path and r["conclusion"] == "success" else []})
    elif path == f"actions/runs/{state['run']['id']}": out(state["run"])
    elif path == "git/blobs":
        data = sys.stdin.buffer.read(); sha = hashlib.sha1(data).hexdigest()
        (fake/"blobs"/sha).write_bytes(data); out({"sha": sha})
    elif path.startswith("git/blobs/"):
        import base64
        sys.stdout.buffer.write(base64.b64decode(json.loads((fake/"blobs"/path[10:]).read_text())["content"]))
    elif path.startswith("git/matching-refs/"): out(state["tags"])
    elif path.startswith("git/ref/tags/"): out({"object": {"sha": state["head"]}})
    elif path.startswith("releases/tags/"):
        out({"draft": False, "prerelease": False, "html_url": "fake", "assets": [
            {"name": f.name, "browser_download_url": f.as_uri()} for f in (fake/"released").iterdir()]})
    else: sys.exit("unexpected api call "+path)
else: sys.exit("unexpected gh call "+" ".join(a))
'''

def archive(text):
    b = io.BytesIO()
    # ZipInfo has a fixed date, so that equal text always gives equal bytes.
    with zipfile.ZipFile(b, "w") as z: z.writestr(zipfile.ZipInfo("file.txt"), text)
    return b.getvalue()

class Publish(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.repo, self.fake, self.dir = (Path(temp.name)/n for n in ("repo", "fake", "archives"))
        for d in (self.repo/"godot", self.repo/"releases", self.fake/"blobs", self.fake/"released", self.fake/"bin", self.dir):
            d.mkdir(parents=True)
        gh = self.fake/"bin"/"gh"
        gh.write_text(f"#!{sys.executable}\n{GH}")
        gh.chmod(gh.stat().st_mode | stat.S_IXUSR)
        self.env = dict(os.environ, FAKE=str(self.fake), GITHUB_REPOSITORY="me/game",
            PATH=f"{gh.parent}{os.pathsep}{os.environ['PATH']}")
        (self.repo/"godot/project.godot").write_text('config/version="1.2.3"\n')
        (self.repo/"releases/v1.2.3.md").write_text("## Changelog\n## Benchmarks\n## Known limitations\n")
        self.git("init", "-q")
        self.target = self.commit()
        (self.dir/Q).write_bytes(archive("qa"))
        (self.dir/S).write_bytes(archive("source"))
        (self.fake/"ci.zip").write_bytes(archive("built by CI"))
        self.state = dict(head=self.target, tags=[], run=dict(id=77, head_sha=self.target, conclusion="success",
            path=".github/workflows/release.yml", head_repository=dict(full_name="me/game")))

    def git(self, *args):
        return subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false", *args],
            cwd=self.repo, check=True, capture_output=True, text=True).stdout.strip()

    def commit(self):
        self.git("add", "-A")
        self.git("commit", "-qm", "x")
        return self.git("rev-parse", "HEAD")

    def tool(self, *args, error=None):
        (self.fake/"state.json").write_text(json.dumps(self.state))
        r = subprocess.run([sys.executable, str(here/"publish.py"), *args], cwd=self.repo, env=self.env, capture_output=True, text=True)
        if error is None:
            self.assertEqual(r.returncode, 0, r.stderr)
        else:
            self.assertNotEqual(r.returncode, 0, "should have been refused")
            self.assertIn(error, r.stderr)
        return r.stdout

    def staged(self):
        self.tool("stage", str(self.dir))
        self.state["head"] = self.commit()

    def edit(self, change):
        path = self.repo/"releases/publish.json"
        spec = json.loads(path.read_text())
        change(next(a for a in spec["assets"] if a["name"] == W))
        path.write_text(json.dumps(spec))

    def released(self):
        return {f.name: f.read_bytes() for f in (self.fake/"released").iterdir()}

    def test_stage_pins_the_ci_build_of_the_target(self):
        self.staged()
        spec = json.loads((self.repo/"releases/publish.json").read_text())
        windows = next(a for a in spec["assets"] if a["name"] == W)
        self.assertEqual(spec["target"], self.target)
        self.assertEqual(windows, dict(name=W, size=len(archive("built by CI")), run=77,
            sha256=hashlib.sha256((self.fake/"ci.zip").read_bytes()).hexdigest()))
        self.assertEqual((self.dir/W).read_bytes(), (self.fake/"ci.zip").read_bytes())
        self.assertEqual(len(list((self.fake/"blobs").iterdir())), 2, "only QA and source are staged as blobs")

    def test_stage_refuses_a_hand_made_windows_zip(self):
        (self.dir/W).write_bytes(archive("built at home"))
        self.tool("stage", str(self.dir), error="is not the CI build")
        self.assertEqual((self.dir/W).read_bytes(), archive("built at home"))
        self.assertFalse((self.repo/"releases/publish.json").exists())

    def test_stage_needs_a_successful_build(self):
        self.state["run"]["conclusion"] = "failure"
        self.tool("stage", str(self.dir), error="No successful Windows Kick Off run")

    def test_check_publishes_nothing(self):
        self.staged()
        self.assertIn("Nothing was published", self.tool("check"))
        self.assertEqual(self.released(), {})

    def test_publish_uploads_the_ci_build(self):
        self.staged()
        self.tool("publish")
        self.assertEqual(self.released(), {W: archive("built by CI"), Q: archive("qa"), S: archive("source")})

    def test_publish_refuses_a_run_that_is_not_the_targets_build(self):
        self.staged()
        for key, bad in (("conclusion", "failure"), ("head_sha", "0"*40), ("path", ".github/workflows/publish.yml"),
                ("head_repository", dict(full_name="fork/game"))):
            with self.subTest(key):
                good, self.state["run"][key] = self.state["run"][key], bad
                self.tool("publish", error="is not a successful Windows build")
                self.state["run"][key] = good
        self.assertEqual(self.released(), {})

    def test_publish_refuses_other_bytes_and_hand_staged_parts(self):
        self.staged()
        (self.fake/"ci.zip").write_bytes(archive("rebuilt"))
        self.tool("publish", error="Digest mismatch")
        self.edit(lambda a: (a.pop("run"), a.update(parts=["0"*40])))
        self.tool("publish", error="must come from a CI run")
        self.assertEqual(self.released(), {})

    def test_publish_refuses_game_changes_after_the_target_and_moved_tags(self):
        self.staged()
        self.state["tags"] = [dict(ref="refs/tags/v1.2.3", object=dict(sha="1"*40))]
        self.tool("publish", error="Refusing to move an existing tag")
        (self.repo/"godot/New.cs").write_text("x")
        self.state["head"] = self.commit()
        self.tool("publish", error="Changes after tested build")
        self.assertEqual(self.released(), {})

if __name__ == "__main__":
    unittest.main()
