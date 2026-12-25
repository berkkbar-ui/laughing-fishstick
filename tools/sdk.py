"""Downloads Epic's C# SDK from the private repository that holds it to build/eos/SDK, which git ignores.

EOS_SDK_TOKEN must be a token that can read berkkbar-ui/eos-sdk. The SDK may only be passed on inside the finished game.
"""
import io
import json
import os
import pathlib
import sys
import urllib.error
import urllib.request
import zipfile

REPO = "https://api.github.com/repos/berkkbar-ui/eos-sdk"
OUT = pathlib.Path(__file__).resolve().parent.parent / "build" / "eos"
KEEP = ("SDK/Source/", "SDK/Bin/EOSSDK-Win64-Shipping.dll", "SDK/Bin/libEOSSDK-Linux-Shipping.so", "SDK/Bin/libEOSSDK-Mac-Shipping.dylib", "ThirdPartyNotices/")


class Away(urllib.request.HTTPRedirectHandler):
    """GitHub sends downloads on to a storage host, which must not see the token."""

    def redirect_request(self, *args):
        request = super().redirect_request(*args)
        if request:
            request.remove_header("Authorization")
        return request


def get(url, accept):
    request = urllib.request.Request(url, headers={"Accept": accept, "User-Agent": "kick-off", "Authorization": f"Bearer {os.environ.get('EOS_SDK_TOKEN', '').strip()}"})
    try:
        return urllib.request.build_opener(Away).open(request).read()
    except urllib.error.HTTPError as error:
        sys.exit(f"FAIL {error.code} {error.reason} for {url}")


releases = json.loads(get(f"{REPO}/releases", "application/vnd.github+json"))
print(f"PASS the token reads the repository: {len(releases)} releases to be seen, {sum(r['draft'] for r in releases)} of them drafts")
assets = [a for r in releases for a in r["assets"] if "CSharp" in a["name"] and a["name"].endswith(".zip")]
if not assets:
    sys.exit("FAIL no C# SDK in any release the token can see. A draft is hidden from a token that can only read: publish the release.")
data = get(assets[0]["url"], "application/octet-stream")
print(f"PASS downloaded {assets[0]['name']}, {len(data) / 1e6:.0f} MB")
with zipfile.ZipFile(io.BytesIO(data)) as archive:
    for name in archive.namelist():
        if name.startswith(KEEP) and not name.endswith("/"):
            archive.extract(name, OUT)
