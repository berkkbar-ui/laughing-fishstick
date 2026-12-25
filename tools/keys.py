"""Says which of the keys for Epic Online Services is wrong, without ever printing one: their form first, then what Epic itself answers.

Reads EOS_PRODUCT_ID, EOS_SANDBOX_ID, EOS_DEPLOYMENT_ID, EOS_CLIENT_ID and EOS_CLIENT_SECRET.
"""
import base64
import json
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request

# The form each value has in Epic's developer portal, Product Settings.
FORMS = {
    "EOS_PRODUCT_ID": r"[0-9a-f]{32}",
    "EOS_SANDBOX_ID": r"[0-9a-f]{32}|p-[0-9a-z]{20,40}",
    "EOS_DEPLOYMENT_ID": r"[0-9a-f]{32}",
    "EOS_CLIENT_ID": r"xyza[0-9A-Za-z]{28}",
    "EOS_CLIENT_SECRET": r"[0-9A-Za-z+/=_-]{40,50}",
}
raw = {name: os.environ.get(name, "") for name in FORMS}
keys = {name: value.strip() for name, value in raw.items()}
bad = 0


def say(good, text):
    global bad
    bad += not good
    print("PASS" if good else "FAIL", text, flush=True)


def ask(client, secret):
    """What Epic answers to this pair: nothing when it is accepted, or the name of the error."""
    pair = base64.b64encode(f"{client}:{secret}".encode()).decode()
    body = urllib.parse.urlencode({"grant_type": "client_credentials", "deployment_id": keys["EOS_DEPLOYMENT_ID"]}).encode()
    request = urllib.request.Request("https://api.epicgames.dev/auth/v1/oauth/token", body, {"Authorization": f"Basic {pair}", "User-Agent": "kick-off"})
    try:
        urllib.request.urlopen(request, timeout=30).read()
        return ""
    except urllib.error.HTTPError as error:
        try:
            return json.loads(error.read()).get("errorCode", "") or f"HTTP {error.code}"
        except ValueError:
            return f"HTTP {error.code}"


for name, form in FORMS.items():
    value = keys[name]
    fits = [other for other, f in FORMS.items() if re.fullmatch(f, value)]
    hint = "" if name in fits else ": it is empty" if not value else ": it holds more than the value itself" if re.search(r"\s|:|\"|'|=.", value) else f": it is {'shorter' if len(value) < 32 else 'longer'} than expected" if len(value) != 32 and name != "EOS_CLIENT_SECRET" else ": it looks like another kind of value"
    say(name in fits, f"{name} has the form such a value has{hint}")
for a in FORMS:
    for b in FORMS:
        if a < b and keys[a] and keys[a] == keys[b]:
            say(False, f"{a} and {b} hold the same value")

client, secret = keys["EOS_CLIENT_ID"], keys["EOS_CLIENT_SECRET"]
answer = ask(client, secret)
say(answer == "", "Epic accepts the client ID with its secret" + (f": it answers {answer}" if answer else ""))
if answer and ask(secret, client) == "":
    print("     The two are swapped: EOS_CLIENT_ID holds the secret and EOS_CLIENT_SECRET the ID.")
sys.exit(bad > 0)
