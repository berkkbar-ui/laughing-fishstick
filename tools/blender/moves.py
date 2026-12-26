"""The footballers' motion library: recorded human motion where it exists, keyed moves where it does not.

Clips face +y. Times are seconds from the moment that matters (ball contact, landing). The simulation moves the player,
so one-off moves keep only the hips' movement around that path.
"""
import sys
from pathlib import Path
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import bvh, human
from motion import *

RATE = 30


def recording(name, ref, step=4):
    return mend_ankles(retarget(name, bvh.Recording((human.SOURCES / "cmu" / (name + ".bvh")).read_text(), 1, None, step), ref))


def mend_ankles(clip, limit=50):
    """Where a foot marker was lost, the recorded foot flips over. No ankle turns further than limit degrees from rest:
    carry the foot across such frames from the last good one to the next."""
    r = local(clip.rotation)
    for b in (INDEX["Foot0"], INDEX["Foot1"]):
        bad = np.degrees(np.linalg.norm(rotvec(r[:, b]), axis=-1)) > limit
        # The frames next to a flip are on their way into it.
        bad = np.convolve(bad, np.ones(3), "same") > 0
        good = np.flatnonzero(~bad)
        for f in np.flatnonzero(bad):
            after = np.searchsorted(good, f)
            a, c = good[max(after - 1, 0)], good[min(after, len(good) - 1)]
            turn = rotvec(r[a, b].T @ r[c, b])
            r[f, b] = r[a, b] @ from_rotvec(turn * ((f - a) / (c - a) if c > a else 0))
    clip.rotation = world(r)
    return clip


def soften_feet(clip):
    """Some recordings bend the toes upwards all the time. Keep the toes in line with the foot."""
    for j in "01":
        clip.rotation[:, INDEX["Toe" + j]] = clip.rotation[:, INDEX["Foot" + j]]
    return clip


def one_off(clip, ref, contact, before, after, rate=60, path=.3):
    """Cut around the contact frame, face +y and remove the travel that the simulation supplies."""
    a, b = contact - int(before * clip.rate), contact + int(after * clip.rate)
    pad = clip.sample(np.clip(np.arange(a, b + 1), 0, len(clip) - 1))
    h = pad.hips[:, :2]
    k = int(path * clip.rate)
    window = np.hanning(2 * k + 1)
    window /= window.sum()
    ends = np.concatenate((h[0] + (np.arange(-k, 0)[:, None]) * (h[1] - h[0]), h, h[-1] + (np.arange(1, k + 1)[:, None]) * (h[-1] - h[-2])))
    smooth = np.stack([np.convolve(ends[:, i], window, "valid") for i in (0, 1)], 1)
    pad.hips[:, :2] -= smooth
    out = resample(pad, rate) if rate != clip.rate else pad
    out.info = dict(start=-before)
    return out


def kick(name, source, ref, before, after, contact_y=-.06):
    """A recorded kick with the right foot. The ball leaves along +y. It is hit beside the standing foot, where the boot is lowest and
    nearly at its fastest."""
    c = soften_feet(recording(source, ref, 2))
    q = c.joints(ref)
    toe, plant = q[:, INDEX["Toe1"]], q[:, INDEX["Foot0"]]
    speed = np.linalg.norm(np.gradient(toe, axis=0), axis=1) * c.rate
    k = int(speed.argmax())
    # Follow the toe from its fastest point to where it passes the standing foot.
    d = toe[min(k + 3, len(toe) - 1)] - toe[k - 3]
    d = d / np.linalg.norm(d)
    angle = np.arctan2(d[0], d[1])
    c = c.turned(angle, c.hips[k])
    q = c.joints(ref)
    toe, plant = q[:, INDEX["Toe1"]], q[:, INDEX["Foot0"]]
    while toe[k, 1] < plant[k, 1] + contact_y:
        k += 1
    while toe[k - 1, 1] > plant[k - 1, 1] + contact_y:
        k -= 1
    out = one_off(c, ref, k, before, after)
    out.name = name
    return out


def compact(clip, bones, gain):
    """The same move with less swing: every pose of the named bones is brought nearer to the one at contact."""
    r = local(clip.rotation)
    k = int(round(-clip.info["start"] * clip.rate))
    for b in bones:
        i = INDEX[b]
        r[:, i] = r[k, i] @ from_rotvec(rotvec(r[k, i].T @ r[:, i]) * gain)
    clip.rotation = world(r)
    return clip


def sprint(run, fast):
    """No free recording is faster than 5.3 m/s. Continue the change from run to fast run to a 8.6 m/s sprint:
    larger hip and arm swing, and a heel that folds up under the body."""
    a, b = local(run.rotation), local(fast.rotation)
    r = np.zeros_like(b)
    for i, bone in enumerate(MBONES):
        mean = orthonormal(b[:, i].mean(0)[None])[0]
        swing = rotvec(mean.T @ b[:, i])
        gain = dict(Thigh=1.30, Leg=1.16, Foot=1.05, Arm=1.30, Fore=1.1, Spine=1.15, Ribs=1.15, Chest=1.15).get(bone.rstrip("01"), 1.0)
        r[:, i] = mean @ from_rotvec(swing * gain)
    out = Clip("Sprint", world(r), fast.hips.copy(), SAMPLES / .48, loop=True, speed=8.6, duration=.48)
    out.hips[:, 2] += .012
    return out


def backwards(cycle_, name):
    """Backward running is close to forward running played in reverse, with an upright trunk."""
    c = cycle_.copy()
    c.rotation, c.hips = c.rotation[::-1].copy(), c.hips[::-1].copy()
    # The left foot has to land at sample 0 again: reversed, it lands where it used to leave the ground.
    c.rotation = np.roll(c.rotation, int(.34 * SAMPLES), 0)
    c.hips = np.roll(c.hips, int(.34 * SAMPLES), 0)
    up = local(c.rotation)
    for b, lean in (("Spine", 5), ("Ribs", 4)):
        up[:, INDEX[b]] = up[:, INDEX[b]] @ euler(lean)
    c.rotation = world(up)
    c.name = name
    return c


def closed(clip, a, b, name, speed):
    """One loop of SAMPLES poses from frame a to frame b, with the seam spread over the loop and the travel removed."""
    one = clip.sample(a + (b - a) * np.arange(SAMPLES + 1) / SAMPLES)
    one.hips -= np.linspace(0, 1, SAMPLES + 1)[:, None] * (one.hips[-1] - one.hips[0])
    one.hips[:, :2] -= one.hips[:, :2].mean(0)
    w = np.linspace(0, 1, SAMPLES + 1)[:, None, None, None]
    gap = one.rotation[:1] @ np.swapaxes(one.rotation[-1:], -1, -2)
    one.rotation = orthonormal((1 - w) * one.rotation + w * (gap @ one.rotation))
    one = one.cut(0, SAMPLES)
    duration = (b - a) / clip.rate
    return Clip(name, one.rotation, one.hips, SAMPLES / duration, loop=True, speed=speed, duration=duration)


def alongside(clip, path):
    """The clip as somebody sees it who moves and turns along its path. The simulation supplies that path, bends included."""
    h, k = clip.hips[:, :2], int(path * clip.rate)
    window = np.hanning(2 * k + 3)[1:-1]
    window /= window.sum()
    ends = np.concatenate((h[0] + np.arange(-k, 0)[:, None] * (h[1] - h[0]), h, h[-1] + np.arange(1, k + 1)[:, None] * (h[-1] - h[-2])))
    way = np.stack([np.convolve(ends[:, i], window, "valid") for i in (0, 1)], 1)
    step = np.gradient(way, axis=0) * clip.rate
    # Somebody who hardly moves has no course: he keeps the last one.
    course, moving = np.unwrap(np.arctan2(step[:, 0], step[:, 1])), np.linalg.norm(step, axis=1) > .8
    course = np.interp(np.arange(len(h)), np.flatnonzero(moving), course[moving])
    out = clip.turned(course, np.concatenate((way, np.zeros((len(h), 1))), 1))
    out.hips[:, :2] -= way
    return out


def timed(clip, marks, rate, path=.12):
    """A clip whose times run through the given pairs of time and recorded frame."""
    times, frames = np.array(marks, float).T
    at = np.interp(times[0] + np.arange(int(round((times[-1] - times[0]) * rate)) + 1) / rate, times, frames) if len(marks) < 3 else \
        pchip(times, frames[:, None], times[0] + np.arange(int(round((times[-1] - times[0]) * rate)) + 1) / rate)[:, 0]
    out = alongside(clip, path).sample(at)
    out.rate, out.info = rate, dict(start=times[0])
    return out


def rounded(clip, harmonics=7):
    """A loop without the knock of its seam: only the first harmonics of every curve are kept."""
    def low(x):
        c = np.fft.rfft(x, axis=0)
        c[harmonics + 1:] = 0
        return np.fft.irfft(c, len(x), axis=0)
    clip.rotation, clip.hips = orthonormal(low(clip.rotation)), low(clip.hips)
    return clip


def facing(clip, frames):
    """Turn the clip so that the player faces +y on average over the given frames."""
    return clip.turned(-np.mean(clip.heading()[frames]), clip.hips[0])


def add(clip, bones, pitch, start=None):
    """Add a forward bend in degrees, one value per frame, shared by the named bones."""
    r = local(clip.rotation)
    for b in bones:
        for f in range(len(clip)):
            r[f, INDEX[b]] = r[f, INDEX[b]] @ euler(-pitch[f] / len(bones))
    clip.rotation = world(r)
    return clip


def carried(clip, ref, pelvis, trunk, neck, taller=0.):
    """The same gait with the trunk carried as footballers carry it. The recorded men stoop, and their heads hang forward and are thrown back again.
    pelvis, trunk and neck are how far each leans forward on average, in degrees; the head stays level. The swing around that average stays as it was
    recorded, and the ankles stay where they were. taller: how much higher the hips are, in metres, which straightens the knees."""
    g, ankles = clip.rotation, clip.joints(ref)
    lean = lambda b: np.degrees(np.arctan2(*(g[:, INDEX[b]] @ (0, 0, 1.)).mean(0)[1:]))
    wanted = dict(Hips=pelvis, Spine=pelvis + (trunk - pelvis) / 3, Ribs=pelvis + (trunk - pelvis) * 2 / 3, Chest=trunk, Neck=neck, Head=0)
    by = {b: euler(lean(b) - v) for b, v in wanted.items()}
    for b in MBONES:
        if not b.startswith(("Thigh", "Leg", "Foot", "Toe")):
            g[:, INDEX[b]] = by.get(b, by["Chest"]) @ g[:, INDEX[b]]
    clip.hips = clip.hips + (0, 0, taller)
    now, o = clip.joints(ref), ref["offset"]
    for j in "01":
        upper, lower, foot = (INDEX[b + j] for b in ("Thigh", "Leg", "Foot"))
        for f in range(len(clip)):
            root, was = now[f, upper], ankles[f]
            knee, ankle = limb_ik(root, was[foot], np.linalg.norm(o[lower]), np.linalg.norm(o[foot]), was[lower] - (was[upper] + was[foot]) / 2)
            g[f, upper] = rig.swing(was[lower] - was[upper], knee - root) @ g[f, upper]
            g[f, lower] = rig.swing(was[foot] - was[lower], ankle - knee) @ g[f, lower]
    return clip


def envelope(clip, *keys):
    t = clip.info["start"] + np.arange(len(clip)) / clip.rate
    return pchip([k[0] for k in keys], np.array([[k[1]] for k in keys], float), t)[:, 0]


# Key poses. x is right, y ahead, z up. Hands are measured from the shoulder in the chest's frame.
UP = dict(hand0=(-.10, .10, .50), hand1=(.10, .10, .50), elbow0=(-1, .2, 0), elbow1=(1, .2, 0))
CROUCH = dict(hips=(0, -.08, .84), body=(14, 0, 0), bend=(16, 0, 0), head=(-22, 0, 0), foot0=(-.24, .02, .092), foot1=(.24, .02, .092),
              toe0=(0, 14), toe1=(0, -14), knee0=(-.25, 1, 0), knee1=(.25, 1, 0),
              hand0=(-.24, .30, -.26), hand1=(.24, .30, -.26), elbow0=(-1, -.5, -.3), elbow1=(1, -.5, -.3), wrist0=(25, 0, 0), wrist1=(25, 0, 0))
# On his toes and ready to go either way, without squatting.
READY = {**CROUCH, **dict(hips=(0, -.05, .900), body=(9, 0, 0), bend=(9, 0, 0), head=(-13, 0, 0), foot0=(-.20, .02, .092), foot1=(.20, .02, .092),
                          hand0=(-.19, .24, -.34), hand1=(.19, .24, -.34))}
LYING = dict(flat0=(0,), flat1=(0,), toe0=(25, 0), toe1=(25, 0))
RUN = dict(hips=(0, 0, .93), body=(8, 0, 0), bend=(8, 0, 0), head=(-10, 0, 0), foot0=(-.10, .30, .14), foot1=(.10, -.42, .30), toe1=(45, 0),
           hand0=(-.10, -.18, -.38), hand1=(.06, .34, -.18), elbow0=(-.4, -1, .1), elbow1=(.5, -1, -.4))


def dive(name, ref, hips, roll):
    """A save to the keeper's right. Time 0 is full stretch, and from there he falls freely."""
    x, z = hips
    low = z < .5
    land = (-.8 + (.64 + 2 * 9.81 * (z - .2)) ** .5) / 9.81
    fall = lambda t: z - .8 * t - 4.905 * t * t
    down = min(land + .2, .52)
    return keyed(name, ref, [
        (-.42, CROUCH),
        (-.26, dict(hips=(.16, .02, .70 if not low else .62), body=(16, 22, 0), bend=(12, 6, 0), head=(-18, -8, -16), foot1=(.42, .06, .092), foot0=(-.26, 0, .11), toe0=(20, 10),
                    hand0=(-.02, .34, -.10), hand1=(.24, .34, -.12), wrist0=(10, 0, 0), wrist1=(10, 0, 0))),
        (-.12, dict(hips=(x * .55, .04, z * .8 + .12), body=(8, roll * .62, 0), bend=(2, 10, 0), head=(-8, -14, -20), foot1=(.40, .02, .12), toe1=(38, -10),
                    foot0=(-.18, .16, .34), knee0=(.1, 1, .5), flat0=(.3,), hand0=(.10, .34, .26), hand1=(.12, .24, .36), elbow0=(-1, .4, 0), elbow1=(1, .1, -.4))),
        (0, dict(hips=(x, .04, z), body=(4, roll, 0), bend=(-6, 8, 0), head=(0, -14, -14), foot1=(x - .74, -.12, max(.12, z - .34)), foot0=(x - .52, .20, z + .06),
                 knee0=(.6, 1, .2), knee1=(.2, 1, 0), hand0=(.10, .16, .50), hand1=(.02, .10, .55), **LYING)),
        (land * .6, dict(hips=(x + .13, .03, fall(land * .6)), body=(3, roll * .4 + 53, 0), bend=(-2, 0, 0), foot1=(x - .62, -.11, max(.12, fall(land * .6) - .22)),
                         foot0=(x - .45, .18, fall(land * .6) + .12), hand1=(-.04, .14, .53))),
        # Hip, side and shoulder take the ground one after the other, with the lower arm in front of him on the grass.
        (land, dict(hips=(x + .20, .02, .20), body=(2, 86, 0), bend=(0, -8, 0), head=(0, -22, -10), foot1=(x - .58, -.10, .12), foot0=(x - .44, .14, .40),
                    hand0=(.08, .22, .46), hand1=(-.16, .26, .42))),
        (down, dict(hips=(x + .26, 0, .18), body=(-2, 90, 0), bend=(8, -10, 0), head=(-4, -18, 0), foot1=(x - .46, .10, .11), foot0=(x - .34, .30, .27),
                    hand0=(.10, .32, .18), hand1=(-.18, .32, .16))),
        (.72, dict(hips=(x + .16, -.02, .33), body=(24, 52, 0), bend=(16, -14, 0), head=(-10, -12, 0), foot1=(x - .20, -.24, .12), foot0=(x - .10, .28, .10), flat0=(1,), toe0=(0, 10),
                   knee0=(-.2, 1, .4), knee1=(.8, .6, .2), hand1=(.10, .28, -.38), hand0=(-.18, .30, -.24), elbow0=(-1, -.6, 0), elbow1=(.8, -.4, .4))),
        (.92, dict(hips=(x * .6, -.04, .60), body=(30, 16, 0), bend=(20, -4, 0), head=(-26, 0, 0), foot0=(-.16, .20, .092), foot1=(.20, -.34, .16), toe1=(48, 0), flat1=(1,), knee1=(.3, 1, 0),
                   hand1=(.16, .26, -.36), hand0=(-.18, .28, -.28))),
        (1.14, CROUCH),
        (1.36, STAND)], start={**STAND, **CROUCH})


def slide(ref):
    """Slide tackle with the right leg leading. Time 0 is the moment the hip drops."""
    return keyed("Slide", ref, [
        (-.06, RUN),
        (.07, dict(hips=(0, -.04, .60), body=(-16, 6, 0), bend=(14, 0, 0), head=(6, 0, 0), foot1=(.10, .62, .20), foot0=(-.10, -.16, .14), knee0=(-.5, 1, 0),
                   hand0=(-.30, -.16, -.30), hand1=(.34, .22, -.10), toe1=(10, 0), flat1=(.4,), flat0=(.3,), toe0=(30, 0))),
        (.20, dict(hips=(-.02, -.10, .19), body=(-44, -14, 0), bend=(24, 4, 0), head=(14, 0, 0), foot1=(.10, .80, .12), foot0=(-.04, .18, .11), knee0=(-1, .3, .05), knee1=(.1, .3, 1),
                   hand0=(-.26, -.24, -.38), elbow0=(-.6, -.6, .4), hand1=(.40, .20, .06), flat1=(0,), toe1=(-4, 0), flat0=(0,), toe0=(40, 0))),
        (.46, dict(hips=(-.02, -.12, .17), body=(-48, -16, 0), bend=(28, 4, 0), foot1=(.10, .76, .12), hand1=(.36, .26, .02))),
        (.62, dict(hips=(-.02, -.04, .26), body=(-20, -10, 0), bend=(26, 2, 0), head=(4, 0, 0), foot1=(.12, .50, .10), foot0=(-.06, -.04, .11), hand0=(-.22, -.06, -.46), hand1=(.24, .34, -.12))),
        (.78, dict(hips=(0, .06, .52), body=(16, -4, 0), bend=(22, 0, 0), head=(-14, 0, 0), foot1=(.13, .34, .092), flat1=(1,), toe1=(0, -4), knee1=(.2, 1, 0),
                   foot0=(-.12, -.28, .20), knee0=(-.15, 1, -.2), toe0=(70, 0), hand0=(-.18, .16, -.42), hand1=(.18, .30, -.30))),
        (.95, dict(hips=(0, .02, .83), body=(14, 0, 0), bend=(10, 0, 0), foot1=(.13, .10, .092), foot0=(-.12, -.22, .14), flat0=(1,), toe0=(24, 4), hand0=(-.16, .10, -.42), hand1=(.16, .18, -.38))),
        (1.12, STAND)])


def hook(ref):
    """Slide tackle on the left hip and hand: the right leg sweeps across in front."""
    return keyed("Hook", ref, [
        (-.06, RUN),
        (.07, dict(hips=(-.04, -.02, .62), body=(-8, -16, 0), bend=(16, -6, 0), head=(4, 6, 0), foot1=(.30, .52, .16), foot0=(-.08, -.20, .14), knee0=(-.6, 1, 0),
                   hand0=(-.40, -.04, -.34), hand1=(.40, .26, -.06), toe1=(10, -10), flat1=(.4,), flat0=(.3,), toe0=(30, 0))),
        (.20, dict(hips=(-.10, -.10, .19), body=(-30, -46, 0), bend=(26, 14, 0), head=(12, 16, 0), foot1=(.30, .74, .13), foot0=(-.02, .06, .11), knee0=(-1, .2, .05), knee1=(.4, .3, 1),
                   hand0=(-.42, -.08, -.24), elbow0=(-.8, -.5, .4), hand1=(.42, .26, .14), flat1=(0,), toe1=(-4, -20), flat0=(0,), toe0=(40, 0), wrist0=(40, 0, 0))),
        (.40, dict(foot1=(-.12, .80, .13), hips=(-.10, -.12, .18), body=(-32, -48, 0), hand1=(.30, .40, .10))),
        (.58, dict(hips=(-.08, -.08, .24), body=(-14, -34, 0), bend=(28, 8, 0), head=(4, 8, 0), foot1=(-.02, .56, .10), foot0=(-.10, -.10, .11), hand1=(.24, .36, -.12))),
        (.78, dict(hips=(-.02, .04, .50), body=(20, -12, 0), bend=(24, 0, 0), head=(-16, 0, 0), foot1=(.12, .34, .092), flat1=(1,), toe1=(0, -4), knee1=(.2, 1, 0),
                   foot0=(-.12, -.30, .20), knee0=(-.15, 1, -.2), toe0=(70, 0), hand0=(-.22, .20, -.44), hand1=(.18, .30, -.30), wrist0=(0, 0, 0))),
        (.95, dict(hips=(0, .02, .83), body=(14, 0, 0), bend=(10, 0, 0), foot1=(.13, .10, .092), foot0=(-.12, -.22, .14), flat0=(1,), toe0=(24, 4), hand0=(-.16, .10, -.42), hand1=(.16, .18, -.38))),
        (1.12, STAND)])


def spine_way(clip, ref, f):
    """Where somebody who lies points with his head, as a turn from straight ahead."""
    q = clip.joints(ref)[f]
    d = q[INDEX["Neck"]] - q[0]
    return np.arctan2(-d[0], d[1])


def rest_on_grass(clip, ref, loose=.0):
    """Lift or lower every frame until the lowest part of the body touches the grass. loose: seconds at the start in which he may fly."""
    thick = dict(Hips=.12, Spine=.11, Ribs=.11, Chest=.12, Neck=.07, Head=.10, Clav=.06, Arm=.06, Fore=.05, Hand=.035, Thigh=.10, Leg=.065, Foot=ref["ankle"], Toe=.03)
    q = clip.joints(ref)
    need = np.max([thick[b.rstrip("01")] - q[:, i, 2] for i, b in enumerate(MBONES)], 0)
    fly = np.arange(len(clip)) < loose * clip.rate
    need[fly] = np.maximum(need[fly], 0)
    k = max(1, int(.06 * clip.rate))
    window = np.hanning(2 * k + 3)[1:-1]
    clip.hips[:, 2] += np.convolve(np.pad(need, k, "edge"), window / window.sum(), "valid")
    return clip


def up_again(down, up, ref, overlap):
    """Somebody who went down in one clip gets up in another. Both lie on the same side, so he keeps the way his head points. While he gets
    up he turns to face ahead, and he ends where he fell from."""
    turn = spine_way(down, ref, len(down) - overlap) - spine_way(up, ref, 0)
    up = up.turned(turn, up.hips[0])
    up.hips[:, :2] += down.hips[-overlap, :2] - up.hips[0, :2]
    t = np.linspace(0, 1, overlap + 2)[1:-1]
    middle = mix(down.cut(len(down) - overlap, len(down)), up.cut(0, overlap), t * t * (3 - 2 * t))
    r = np.concatenate((down.rotation[:-overlap], middle.rotation, up.rotation[overlap:]))
    h = np.concatenate((down.hips[:-overlap], middle.hips, up.hips[overlap:]))
    out = Clip(down.name, r, h, down.rate, **down.info)
    n, a = len(out), len(down) - overlap
    w = np.clip((np.arange(n) - a) / (n - a - 1), 0, 1)
    w = w * w * (3 - 2 * w)
    last = np.angle(np.exp(1j * out.heading()[-1]))
    out = out.turned(-last * w, np.concatenate((out.hips[:, :2], np.zeros((n, 1))), 1))
    out.hips[:, :2] -= w[:, None] * out.hips[-1, :2]
    return out


def paced(clip, *marks):
    """The clip at 60 poses a second, with each (seconds, frame) reached on time."""
    times, frames = np.array(marks, float).T
    t = times[0] + np.arange(int(round((times[-1] - times[0]) * 60)) + 1) / 60
    out = clip.sample(pchip(times, frames[:, None], t)[:, 0])
    out.rate, out.info = 60, dict(start=times[0])
    return out


def stay(clip, frames=1):
    """The clip where it began: only its first frame's place is taken out, for a man whom the simulation has stopped."""
    out = clip.copy()
    out.hips[:, :2] -= out.hips[:frames, :2].mean(0)
    return out


def fall(ref):
    """Brought down while running: a trip and hands out, flat on the chest, and up again over hands and knees."""
    a = keyed("Fall", ref, [
        (-.04, RUN),
        (.10, dict(hips=(0, .08, .82), body=(30, 4, 0), bend=(14, 0, 0), head=(-20, 0, 0), foot0=(-.10, -.34, .34), foot1=(.10, -.30, .20), toe0=(50, 0), toe1=(40, 0),
                   hand0=(-.20, .38, -.12), hand1=(.20, .40, -.10), wrist0=(35, 0, 0), wrist1=(35, 0, 0), elbow0=(-1, -.3, -.3), elbow1=(1, -.3, -.3))),
        (.26, dict(hips=(.02, .16, .46), body=(62, 8, 0), bend=(-8, 0, 0), head=(-34, 0, 0), foot0=(-.10, -.46, .30), foot1=(.12, -.52, .22), knee0=(-.2, .6, -1), knee1=(.2, .6, -1), **{**LYING, "toe0": (35, 0), "toe1": (35, 0)},
                   hand0=(-.24, .40, -.02), hand1=(.24, .38, .06))),
        (.42, dict(hips=(.04, .22, .17), body=(84, 6, 0), bend=(-14, 0, 0), head=(-30, 0, 0), foot0=(-.08, -.58, .34), foot1=(.14, -.64, .22), hand0=(-.26, .20, .16), hand1=(.24, .18, .20), wrist0=(70, 0, 0), wrist1=(70, 0, 0))),
        (.62, dict(hips=(.04, .26, .14), body=(88, 0, 0), bend=(-6, 0, 0), head=(-16, 0, 0), foot0=(-.10, -.62, .12), foot1=(.12, -.64, .10)))], rate=60)
    b = paced(recording("139_16", ref, 2), (0, 100), (.35, 134), (.75, 172), (1.02, 198), (1.38, 226))
    return rest_on_grass(up_again(a, b, ref, 12), ref, .3)


def tumble(ref):
    """Tripped at a run: over one shoulder, and out of the roll onto the feet."""
    c = alongside(facing(recording("127_23", ref, 2), range(8, 20)), .5)
    return rest_on_grass(paced(c, (-.04, 20), (.55, 57), (1.0, 92), (1.45, 122), (1.92, 150)), ref, .5)


def topple(ref):
    """Knocked over backwards: the feet go, he lands on his seat and rolls up again over one hand."""
    a = facing(recording("90_18", ref, 2), range(20, 36))
    b = recording("140_09", ref, 2)
    a, b = paced(stay(a), (-.04, 40), (.42, 66), (.72, 80)), paced(b, (0, 128), (.35, 178), (.85, 238), (1.3, 292))
    return rest_on_grass(up_again(a, b, ref, 14), ref, .3)


def library(ref):
    out = []

    def put(name, clip, **info):
        clip.name = name
        clip.info.update(info)
        out.append(clip)
        return clip

    # Gaits. Sample 0 is the landing of the left foot.
    walk, jog = cycle(recording("82_12", ref), ref), cycle(recording("02_03", ref), ref)
    easy, fast = cycle(recording("104_37", ref), ref), cycle(recording("78_12", ref), ref)
    put("WalkBack", carried(backwards(walk, ""), ref, 2, 2, 7, .012)), put("JogBack", carried(backwards(jog, ""), ref, 4, 5, 9, .012))
    put("Sprint", carried(sprint(easy, fast), ref, 9, 11, 14))
    put("Walk", carried(walk, ref, 2, 2, 7, .012)), put("Jog", carried(jog, ref, 4, 7, 11, .014))
    put("Run", carried(easy, ref, 6, 9, 13, .008)), put("Fast", carried(fast, ref, 8, 11, 14, .006))
    # Four other runners: one upright with his arms close, one low and driving, one who throws his arms and shoulders about and one who takes it easy.
    # Every footballer runs a little like one of them. And a walk of somebody who has all the time in the world.
    put("Upright", carried(cycle(recording("35_22", ref), ref), ref, 4, 5, 9, .008)), put("Driving", carried(cycle(recording("127_07", ref), ref), ref, 12, 17, 18, .02))
    put("Loose", carried(cycle(recording("104_48", ref), ref), ref, 6, 11, 14, .010)), put("Easy", carried(cycle(recording("09_01", ref), ref), ref, 4, 7, 11, .008))
    put("Stroll", carried(cycle(recording("35_01", ref), ref), ref, 1, 1, 6, .014))
    # Sideways steps to the right.
    c = recording("141_33", ref)
    put("StepRight", carried(closed(facing(c, range(57, 95)), 57, 94, "", 1.35), ref, 5, 6, 10))
    c = recording("78_29", ref)
    put("Shuffle", carried(closed(facing(c, range(19, 34)), 19, 34, "", 3.0), ref, 12, 22, 20, .05))
    # Changes of pace. The time of a start is the stride phase: the right foot lands at .5 and the left one at 1. The time of a stop is what is
    # left of the way to a standstill, when the studs brake at 9 m/s2: the recorded speed at t is -9 t.
    put("Start", timed(recording("127_17", ref, 2), [(0, 138), (.5, 161), (1, 185), (1.125, 190)], SAMPLES))
    put("Stop", timed(recording("143_02", ref, 2), [(-.56, 26), (-.40, 37), (-.17, 48), (-.03, 62), (.35, 88)], 60))
    put("Skid", compact(timed(recording("127_05", ref, 2), [(-.42, 32), (-.27, 47), (-.17, 60), (-.05, 73), (.12, 88), (.62, 122)], 60), ("Arm1", "Fore1"), .55))
    # Through a bend to the left. The right foot, on the outside, lands wide.
    c = alongside(recording("127_15", ref, 2), .12)
    c = c.sample(pchip([0, .5, 1], np.array([[20.], [41.], [58.]]), np.arange(SAMPLES + 1) / SAMPLES)[:, 0])
    bend = closed(c, 0, SAMPLES, "", 3.4)
    bend.rotation, bend.hips = np.roll(bend.rotation, SAMPLES // 2, 0), np.roll(bend.hips, SAMPLES // 2, 0)
    put("Bend", carried(rounded(bend), ref, 9, 13, 15, .02))
    # Standing.
    put("Stand", keyed("", ref, [(0, {}), (1.0, dict(hips=(.012, 0, .984), bend=(1, 0, 1), hand0=(-.13, .10, -.465))), (2.1, dict(hips=(-.014, .004, .981), body=(0, -.6, 0), bend=(3, .5, -1))), (3.2, {**STAND})]), loop=True)
    put("Ready", keyed("", ref, [(0, READY), (.55, dict(hips=(.02, -.045, .910), hand0=(-.19, .25, -.33))), (1.1, dict(hips=(-.02, -.05, .898), hand1=(.19, .25, -.33))), (1.6, READY)], start={**STAND, **READY}), loop=True)

    # Kicks with the right foot, time 0 at contact.
    put("Shot", kick("", "11_01", ref, .45, .60)), put("Shot2", kick("", "10_01", ref, .45, .60)), put("Shot3", kick("", "10_05", ref, .45, .55))
    put("Snap", kick("", "74_04", ref, .36, .50)), put("Drive", kick("", "10_02", ref, .45, .55))
    # With everything he has: the leg drawn far back and the arms flung out, then high through the ball.
    wide = ("Thigh1", "Leg1", "Arm0", "Arm1", "Spine", "Ribs")
    back, through = compact(kick("", "10_03", ref, .60, .60), wide, 1.15), compact(kick("", "11_01", ref, .60, .60), wide, 1.2)
    put("Blast", mix(back, through, envelope(back, (-.60, 0), (-.13, 0), (.02, 1), (.60, 1))))
    put("Lob", kick("", "10_06", ref, .45, .55)), put("Pass", compact(kick("", "74_05", ref, .36, .45), ("Thigh1", "Leg1", "Foot1", "Toe1"), .6))
    # Volley: the shot, hit waist high with the trunk falling away.
    v = kick("", "11_01", ref, .45, .60)
    lift = envelope(v, (-.45, 0), (-.16, 6), (0, 26), (.2, 18), (.6, 0))
    r = local(v.rotation)
    for f in range(len(v)):
        r[f, INDEX["Thigh1"]] = euler(lift[f] * 1.3, 0, 0) @ r[f, INDEX["Thigh1"]]
        r[f, INDEX["Spine"]] = r[f, INDEX["Spine"]] @ euler(lift[f] * .7, -lift[f] * .5, 0)
    v.rotation = world(r)
    put("Volley", v)
    # Headers: a recorded standing jump with an arched back that snaps through the ball.
    c = facing(recording("118_20", ref), range(20))
    k = int(c.hips[:, 2].argmax())
    head = one_off(c, ref, k, .55, .62, rate=60)
    bend = envelope(head, (-.55, 0), (-.30, 8), (-.10, -24), (-.04, -20), (.05, 34), (.22, 16), (.55, 0))
    add(head, ("Spine", "Ribs", "Chest"), bend), add(head, ("Neck", "Head"), bend * .55)
    put("Header", head)
    put("Nod", keyed("", ref, [
        (-.34, {}), (-.12, dict(hips=(0, -.06, .92), body=(-4, 0, 0), bend=(-20, 0, 0), head=(-14, 0, 0), foot1=(.12, .20, .092), foot0=(-.13, -.16, .11), toe0=(18, 6), hand0=(-.36, .20, -.18), hand1=(.36, .20, -.18))),
        (0, dict(hips=(0, .06, .94), body=(8, 0, 0), bend=(20, 0, 0), head=(10, 0, 0), hand0=(-.34, -.10, -.26), hand1=(.34, -.10, -.26))), (.16, dict(bend=(22, 0, 0), head=(4, 0, 0))), (.45, STAND)], rate=60))
    # Receiving.
    put("Chest", keyed("", ref, [
        (-.32, {}), (-.10, dict(hips=(0, .02, .92), body=(-6, 0, 0), bend=(-22, 0, 0), head=(26, 0, 0), foot1=(.13, .18, .092), foot0=(-.14, -.18, .11), toe0=(16, 8), hand0=(-.44, .16, -.14), hand1=(.44, .16, -.14))),
        (.03, dict(hips=(0, -.03, .88), bend=(-16, 0, 0))), (.22, dict(bend=(12, 0, 0), body=(4, 0, 0), hips=(0, 0, .91), head=(16, 0, 0), hand0=(-.30, .12, -.32), hand1=(.30, .12, -.32))), (.5, STAND)], rate=60))
    put("Trap", keyed("", ref, [
        (-.26, {}), (-.06, dict(hips=(-.07, 0, .92), body=(4, -4, 0), bend=(8, 0, 0), head=(16, 0, 0), foot1=(.12, .38, .16), toe1=(-14, -38), knee1=(.7, 1, 0), hand0=(-.36, .10, -.26), hand1=(.32, .02, -.32))),
        (.05, dict(foot1=(.12, .26, .13), hips=(-.06, -.02, .91))), (.22, dict(foot1=(.13, .06, .12), hips=(-.02, 0, .94))), (.4, STAND)], rate=60))
    # Defending.
    put("Stab", keyed("", ref, [
        (-.16, dict(hips=(0, 0, .88), body=(10, 0, 0), bend=(10, 0, 0), head=(-6, 0, 0), foot0=(-.16, .02, .092), foot1=(.16, -.14, .12), toe1=(20, 0), hand0=(-.30, .20, -.24), hand1=(.30, .10, -.28))),
        (-.02, dict(hips=(.02, .16, .76), body=(4, -4, 0), bend=(20, 0, 0), foot0=(-.14, -.10, .11), toe0=(18, 0), foot1=(.14, .74, .13), toe1=(-8, -30), knee1=(.3, 1, 0), hand0=(-.36, .26, -.16), hand1=(.36, -.10, -.24))),
        (.08, dict(hips=(.02, .20, .74), foot1=(.14, .78, .11))), (.24, dict(hips=(0, .06, .84), foot1=(.15, .32, .11), foot0=(-.14, -.16, .11), bend=(12, 0, 0))), (.44, STAND)], rate=60))
    # A long lunge with the back knee near the grass, and a square block with the inside of the foot.
    put("Lunge", keyed("", ref, [
        (-.16, dict(hips=(0, 0, .86), body=(12, 0, 0), bend=(12, 0, 0), head=(-8, 0, 0), foot0=(-.14, .04, .092), foot1=(.14, -.20, .14), toe1=(28, 0), hand0=(-.30, .24, -.22), hand1=(.30, -.02, -.30))),
        (-.02, dict(hips=(0, .24, .68), body=(12, -8, 0), bend=(24, -4, 0), head=(-14, 4, 0), foot0=(-.13, -.30, .15), toe0=(52, 0), knee0=(-.1, 1, -.5), foot1=(.10, .88, .12), toe1=(-6, -16), knee1=(.2, 1, 0), hand0=(-.34, .34, -.10), hand1=(.40, -.20, -.18))),
        (.08, dict(hips=(0, .28, .66), foot1=(.10, .92, .11))), (.26, dict(hips=(0, .14, .74), body=(16, -2, 0), foot1=(.13, .50, .092), toe1=(0, -4), foot0=(-.13, -.26, .15), hand1=(.34, .06, -.26))), (.48, STAND)], rate=60))
    put("Block", keyed("", ref, [
        (-.16, dict(hips=(-.02, 0, .84), body=(12, 0, 0), bend=(14, 0, 0), head=(-8, 0, 0), foot0=(-.20, .04, .092), toe0=(0, 14), foot1=(.18, -.10, .12), toe1=(16, -20), hand0=(-.40, .20, -.20), hand1=(.40, .16, -.22))),
        (-.02, dict(hips=(-.08, .08, .76), body=(8, -8, 0), bend=(20, -4, 0), head=(-6, 4, 0), foot0=(-.22, .0, .092), foot1=(.12, .52, .13), toe1=(-6, -66), knee1=(.9, .8, 0), hand0=(-.46, .20, -.08), hand1=(.46, .04, -.14))),
        (.08, dict(hips=(-.06, .10, .76), foot1=(.10, .56, .12))), (.24, dict(hips=(-.02, .04, .84), foot1=(.16, .24, .11), toe1=(0, -20), knee1=(.4, 1, 0), bend=(12, 0, 0))), (.44, STAND)], rate=60))
    put("Slide", slide(ref)), put("Hook", hook(ref)), put("Fall", fall(ref)), put("Tumble", tumble(ref)), put("Topple", topple(ref))
    put("Stumble", keyed("", ref, [
        (0, RUN), (.10, dict(hips=(.04, .06, .86), body=(20, 12, 0), bend=(16, 6, 0), head=(-16, 0, 0), foot1=(.18, .30, .13), foot0=(-.10, -.30, .22), toe0=(40, 0), hand0=(-.46, .16, -.04), hand1=(.40, .22, -.10))),
        (.26, dict(hips=(.02, .04, .88), body=(16, -4, 0), bend=(14, -4, 0), foot0=(-.16, .28, .12), toe0=(0, 0), foot1=(.14, -.26, .18), toe1=(36, 0), hand0=(-.36, .20, -.20), hand1=(.40, .06, -.16))), (.5, RUN)], rate=60))
    # Goalkeeping. Dives go to the right.
    put("DiveLow", dive("", ref, (.52, .34), 80)), put("DiveMid", dive("", ref, (.56, .78), 72)), put("DiveHigh", dive("", ref, (.48, 1.12), 52))
    put("Catch", keyed("", ref, [
        (-.34, CROUCH), (-.08, dict(hips=(0, 0, .94), body=(2, 0, 0), bend=(-4, 0, 0), head=(-8, 0, 0), hand0=(-.02, .36, .20), hand1=(.02, .36, .20), wrist0=(30, 0, 0), wrist1=(30, 0, 0))),
        (0, dict(hand0=(.02, .38, .16), hand1=(-.02, .38, .16))), (.18, dict(hips=(0, -.02, .90), bend=(14, 0, 0), hand0=(.08, .26, -.18), hand1=(-.08, .26, -.18), wrist0=(50, 0, 0), wrist1=(50, 0, 0))), (.6, dict(hips=(0, 0, .95), bend=(6, 0, 0), body=(0, 0, 0)))], start={**STAND, **CROUCH}, rate=60))
    put("Gather", keyed("", ref, [
        (-.30, CROUCH), (0, dict(hips=(0, -.10, .52), body=(34, 0, 0), bend=(40, 0, 0), head=(-20, 0, 0), foot0=(-.16, .10, .092), foot1=(.14, -.30, .16), toe1=(52, 0), knee1=(.3, 1, -.2), hand0=(.06, .22, -.44), hand1=(-.06, .22, -.44), wrist0=(-20, 0, 0), wrist1=(-20, 0, 0))),
        (.22, dict(hips=(0, -.06, .66), body=(20, 0, 0), bend=(34, 0, 0), hand0=(.08, .24, -.26), hand1=(-.08, .24, -.26), wrist0=(50, 0, 0), wrist1=(50, 0, 0))), (.62, {**STAND, **dict(hand0=(.08, .26, -.18), hand1=(-.08, .26, -.18), wrist0=(50, 0, 0), wrist1=(50, 0, 0), bend=(8, 0, 0))})], start={**STAND, **CROUCH}))
    put("Hold", keyed("", ref, [(0, dict(hand0=(.08, .26, -.18), hand1=(-.08, .26, -.18), wrist0=(50, 0, 0), wrist1=(50, 0, 0), bend=(8, 0, 0))), (.8, dict(bend=(6, 0, 1))), (1.6, dict(bend=(8, 0, 0)))]), loop=True)
    put("Punch", keyed("", ref, [
        (-.42, CROUCH), (-.20, dict(hips=(0, -.02, .78), bend=(18, 0, 0), hand0=(.02, .20, .02), hand1=(-.02, .20, .02))),
        (0, dict(hips=(0, .10, 1.24), body=(4, 0, 0), bend=(-6, 0, 0), foot0=(-.14, -.10, .40), foot1=(.14, .16, .56), toe0=(50, 0), toe1=(40, 0), hand0=(.10, .30, .46), hand1=(-.10, .30, .46))),
        (.26, dict(hips=(0, .10, .86), body=(10, 0, 0), bend=(12, 0, 0), foot0=(-.16, .02, .092), foot1=(.16, .12, .092), toe0=(0, 6), toe1=(0, -6), hand0=(-.26, .30, .0), hand1=(.26, .30, .0))), (.55, STAND)], start={**STAND, **CROUCH}, rate=60))
    put("Roll", keyed("", ref, [
        (-.50, dict(hand0=(-.1, .3, -.2), hand1=(.06, .3, -.3))), (-.22, dict(hips=(0, -.06, .84), body=(12, 0, -14), bend=(16, 0, -20), foot0=(-.13, .30, .092), foot1=(.13, -.36, .16), toe1=(44, 0), hand1=(.16, -.42, -.28), hand0=(-.24, .34, -.20))),
        (0, dict(hips=(0, .16, .70), body=(30, 0, 4), bend=(26, 0, 14), head=(-24, 0, 0), hand1=(.06, .28, -.46), hand0=(-.36, -.02, -.20))), (.18, dict(hand1=(.02, .50, -.04), hips=(0, .18, .74))), (.6, STAND)], rate=60))
    # The ball leaves from behind and over the head with both feet on the ground.
    put("Throw", keyed("", ref, [
        (-.62, {**UP, **dict(hand0=(.10, .24, .40), hand1=(-.10, .24, .40), foot1=(.12, .10, .092), foot0=(-.13, -.20, .11), toe0=(16, 0))}),
        (-.22, dict(hips=(0, .02, .90), body=(-8, 0, 0), bend=(-30, 0, 0), head=(10, 0, 0), hand0=(.12, -.22, .30), hand1=(-.12, -.22, .30), elbow0=(-.4, .6, 1), elbow1=(.4, .6, 1), foot0=(-.13, -.30, .15), toe0=(34, 0))),
        (0, dict(hips=(0, .12, .92), body=(10, 0, 0), bend=(12, 0, 0), head=(-4, 0, 0), hand0=(.10, .22, .48), hand1=(-.10, .22, .48))),
        (.16, dict(bend=(34, 0, 0), hand0=(.0, .52, .02), hand1=(.0, .52, .02), wrist0=(-30, 0, 0), wrist1=(-30, 0, 0))), (.6, STAND)], rate=60))
    # Skill moves with the right foot, time 0 in the middle of the move.
    put("Stepover", keyed("", ref, [
        (-.24, RUN), (-.08, dict(hips=(-.06, .02, .86), body=(8, -8, 0), bend=(12, -4, 0), foot0=(-.16, .02, .092), foot1=(-.04, .42, .22), toe1=(0, 0), hand0=(-.40, .16, -.18), hand1=(.40, .06, -.18))),
        (.04, dict(foot1=(.22, .52, .22), hips=(.02, .02, .84), body=(8, 6, 0))), (.16, dict(foot1=(.34, .18, .11), hips=(.10, .02, .82), body=(10, 14, 0), bend=(12, 6, 0))), (.34, dict(hips=(-.02, .02, .88), body=(12, -10, 0), foot0=(-.20, .32, .12), foot1=(.18, -.20, .14))), (.5, RUN)], rate=60))
    put("Feint", keyed("", ref, [
        (-.22, RUN), (0, dict(hips=(.16, .02, .80), body=(12, 20, 0), bend=(14, 8, -10), head=(-8, -10, -10), foot1=(.42, .14, .092), foot0=(-.12, -.10, .13), toe0=(24, 0), hand0=(-.42, .20, -.10), hand1=(.36, -.04, -.22))),
        (.20, dict(hips=(-.06, .04, .84), body=(12, -16, 0), bend=(12, -6, 8), head=(-8, 6, 6), foot0=(-.34, .24, .11), toe0=(0, 0), foot1=(.24, -.24, .16), toe1=(36, 0), hand0=(-.36, -.02, -.22), hand1=(.40, .20, -.14))), (.42, RUN)], rate=60))
    put("Drag", keyed("", ref, [
        (-.24, RUN), (-.04, dict(hips=(-.04, -.02, .88), body=(2, -4, 0), bend=(8, 0, 0), head=(14, 0, 0), foot0=(-.14, -.02, .092), foot1=(.10, .44, .27), toe1=(6, 0), hand0=(-.40, .12, -.20), hand1=(.34, .10, -.24))),
        (.14, dict(foot1=(.11, .06, .25), hips=(-.05, -.08, .87))), (.30, dict(foot1=(.13, -.24, .16), toe1=(24, 0))), (.46, STAND)], rate=60))
    put("Touch", keyed("", ref, [
        (-.16, {}), (0, dict(hips=(-.03, 0, .94), foot1=(.10, .34, .15), toe1=(24, 0), hand0=(-.22, .20, -.36), hand1=(.20, 0, -.42))), (.2, STAND)], rate=60))
    # A full turn over the ball, to the left, out of a recorded spin.
    c = recording("78_13", ref)
    h = c.heading()
    c = c.turned(-h[0], c.hips[0])
    spin = one_off(c, ref, 19, .60, .75, rate=60)
    put("Spin", spin)

    # Emotions. A back flip, a whirl round in the air, a leap for joy out of a deep crouch, and somebody who cannot believe his luck.
    put("Flip", one_off(facing(recording("87_03", ref, 2), range(40)), ref, 78, .56, .74))
    put("Whirl", one_off(facing(recording("75_09", ref, 2), range(60)), ref, 94, .50, .80))
    put("Leap", one_off(facing(recording("02_04", ref, 2), range(10)), ref, 68, .95, 1.05))
    c = recording("79_69", ref, 2)
    put("Happy", paced(stay(facing(c, range(40))), (0, 44), (4.6, 320)))
    fists = dict(hand0=(-.16, .30, .16), hand1=(.16, .30, .16), elbow0=(-1, .1, -.5), elbow1=(1, .1, -.5))
    put("Joy", keyed("", ref, [
        (0, dict(hips=(0, 0, .90), bend=(16, 0, 0), hand0=(-.18, .20, -.30), hand1=(.18, .20, -.30))),
        (.24, dict(hips=(0, 0, 1.16), bend=(-10, 0, 0), foot0=(-.14, -.12, .34), foot1=(.14, .02, .30), toe0=(45, 0), toe1=(45, 0), **UP)),
        (.48, dict(hips=(0, 0, .86), bend=(6, 0, 0), foot0=(-.18, .06, .092), foot1=(.18, -.04, .092), toe0=(0, 8), toe1=(0, -8), **fists)),
        (.74, dict(hips=(0, .02, .95), bend=(-12, 0, 0), head=(-14, 0, 0), hand0=(-.42, .10, .30), hand1=(.42, .10, .30))),
        (1.0, dict(hips=(0, 0, .88), bend=(10, 0, 0), head=(-6, 0, 0), **fists)), (1.3, dict(hips=(0, .02, .95), bend=(-12, 0, 0), hand0=(-.42, .10, .30), hand1=(.42, .10, .30))),
        (1.6, dict(hips=(0, 0, .90), bend=(16, 0, 0), hand0=(-.18, .20, -.30), hand1=(.18, .20, -.30), foot0=(-.13, 0, .092), foot1=(.13, 0, .092)))]), loop=True)
    put("Wings", keyed("", ref, [(0, dict(bend=(0, 10, 0), hand0=(-.52, .04, .16), hand1=(.52, .04, -.10), elbow0=(-.2, -1, 0), elbow1=(.2, -1, 0))),
        (.6, dict(bend=(0, -10, 0), hand0=(-.52, .04, -.10), hand1=(.52, .04, .16))), (1.2, dict(bend=(0, 10, 0), hand0=(-.52, .04, .16), hand1=(.52, .04, -.10)))]), loop=True)
    put("Knees", keyed("", ref, [
        (-.10, RUN), (.16, dict(hips=(0, 0, .52), body=(-14, 0, 0), bend=(-6, 0, 0), foot0=(-.16, -.36, .12), foot1=(.16, -.36, .12), knee0=(-.3, 1, -.3), knee1=(.3, 1, -.3), toe0=(80, 0), toe1=(80, 0), hand0=(-.40, .10, .10), hand1=(.40, .10, .10))),
        (.36, dict(hips=(0, -.06, .47), body=(-18, 0, 0), bend=(-16, 0, 0), head=(-14, 0, 0), hand0=(-.44, .02, .30), hand1=(.44, .02, .30))), (1.6, dict(hand0=(-.40, .06, .34), hand1=(.40, .06, .34))),
        (2.1, dict(hips=(0, .02, .56), body=(12, 0, 0), bend=(10, 0, 0), head=(0, 0, 0), foot1=(.14, .26, .092), toe1=(0, 0), knee1=(.1, 1, 0), hand0=(-.2, .2, -.3), hand1=(.16, .28, -.3))), (2.5, STAND)]))
    put("Despair", keyed("", ref, [
        (0, {}), (.5, dict(hips=(0, 0, .94), bend=(14, 0, 0), head=(24, 0, 0), hand0=(.02, .10, .20), hand1=(-.02, .10, .20), elbow0=(-1, .5, .3), elbow1=(1, .5, .3), wrist0=(40, 0, 0), wrist1=(40, 0, 0))), (1.5, dict(bend=(18, 0, 0), head=(28, 0, 0))),
        (2.2, dict(hips=(0, 0, .945), bend=(12, 0, 0), head=(20, 0, 0), hand0=(-.08, .05, -.36), hand1=(.08, .05, -.36), elbow0=(-1, -.4, 0), elbow1=(1, -.4, 0), wrist0=(0, 0, 0), wrist1=(0, 0, 0))), (3.4, dict(bend=(14, 0, 2), head=(24, 0, 4)))]))
    put("Clap", keyed("", ref, [(0, dict(hand0=(.10, .34, .04), hand1=(.02, .34, .04), elbow0=(-1, 0, -.6), elbow1=(1, 0, -.6))), (.17, dict(hand0=(-.06, .34, .08), hand1=(.14, .34, .08))), (.34, dict(hand0=(.10, .34, .04), hand1=(.02, .34, .04)))]), loop=True)
    put("Point", keyed("", ref, [(0, {}), (.3, dict(hand1=(.10, .52, .14), elbow1=(.6, -.4, -.8))), (.9, {}), (1.3, STAND)]))
    # A goalkeeper's or defender's raised arm appeal.
    put("Appeal", keyed("", ref, [(0, {}), (.25, UP), (1.0, {}), (1.4, STAND)]))
    return out
