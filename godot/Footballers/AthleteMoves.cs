using Godot;
using FootballSim;

// What a footballer does besides running: the clips of kicks, headers, tackles, saves, tricks and falls, of joy and of despair, and how each is laid
// over his gait.
internal sealed partial class Athlete
{
    // Ticks from a keeper's push to full stretch, from Keeper.DiveStep.
    private const float Stretch = 24 / 120f;

    // Seconds since a man who celebrates has come to a stop.
    private float halted;

    private void Emotion(BodyFrame p, float dt)
    {
        halted = p.Cheer < 0 ? 0 : p.Speed < 1.4f ? halted + dt : halted > 0 && p.Speed < 2.5f ? halted : 0;
        // Nobody throws his arms about next to an opponent.
        float room = next is { glad: true } && p.Cheer >= 0 ? 1 : Ease(.65f, 1.3f, distance);
        if (p.Cheer >= 0)
        {
            float w = Ease(0, .3f, p.Cheer) * room;
            var party = (Match.Rejoice)p.Party;
            if (party == Match.Rejoice.KneeSlide && p.Cheer > 1.75f && p.Cheer < 4.6f)
            {
                Knees.Sample(p.Cheer - 1.85f, layer);
                pose.Blend(layer, Ease(1.75f, 1.95f, p.Cheer) * (1 - Ease(4.1f, 4.6f, p.Cheer)));
                footless = 1;
                return;
            }
            if (p.Speed > 1.5f && halted == 0)
            {
                // The scorer spreads his arms like wings, and so do some of those who run after him. In a crowd nobody does.
                if (p.Party < 0 && id % 3 != 0) return;
                Wings.Sample(p.Cheer / Wings.Duration + id * .31f, layer);
                pose.BlendUpper(layer, w * .9f * Ease(1, 2, distance));
                return;
            }
            // What he has in mind, once, and then joy like everybody else's.
            var act = party switch { Match.Rejoice.Whirl => Whirl, Match.Rejoice.Leap => Leap, Match.Rejoice.Flip => Flip, _ => p.Party < 0 && id % 4 == 2 ? Leap : null };
            float t = halted - .15f + (act?.Start ?? 0), late = act == null ? 9 : act.End - t;
            if (act != null && late > 0)
            {
                act.Sample(t, layer, id % 2 == 0);
                pose.Blend(layer, Mathf.Min(Ease(act.Start, act.Start + .2f, t), Ease(0, .25f, late)));
                footless = 1;
                return;
            }
            if (Glad(p) != Gesture.None) return;
            var clip = (id % 5) switch { 1 => Clap, 3 => Happy, _ => Joy };
            clip.Sample(clip.Loop ? p.Cheer / clip.Duration + id * .23f : clip.Start + Mathf.PosMod(p.Cheer, clip.End - clip.Start), layer);
            pose.Blend(layer, w * Ease(0, .4f, halted));
            footless = 1;
            return;
        }
        if (p.Gloom >= 0)
        {
            float w = Ease(0, .5f, p.Gloom);
            Despair.Sample(p.Gloom - id * .11f, layer, id % 2 == 0);
            pose.BlendUpper(layer, w * room * (1 - Ease(1, 3, p.Speed) * .7f));
        }
    }

    // Whole-body clip on top of the gait.
    // run: how far the legs keep the steps they are in, because the ground moves on under a runner whatever his upper body does.
    private void Play(MotionClip clip, float t, bool mirror, float weight, float hold = 1, float run = 0)
    {
        if (weight <= 0) return;
        clip.Sample(t, layer, mirror);
        if (run <= 0) pose.Blend(layer, weight);
        else
        {
            pose.BlendUpper(layer, weight);
            pose.BlendLegs(layer, weight * (1 - run));
        }
        busy = Mathf.Max(busy, weight * hold);
        stance = Mathf.Max(stance, weight * hold * (1 - run));
    }

    private void Actions(BodyFrame p)
    {
        float t = p.Age;
        bool left = p.Foot == 0;
        if (p.Shield > .05f)
        {
            // Hold the opponent off with a low, wide base and a raised arm.
            Ready.Sample(0, layer);
            pose.BlendUpper(layer, .75f * p.Shield);
        }
        if (p.Holding)
        {
            Hold.Sample(0, layer);
            pose.BlendUpper(layer, Ease(.05f, .3f, p.Grip), true);
        }
        if (p.Skill != Trick.None) PlaySkill(p);
        else if (p.Contact != Touch.Chest)
        {
            // The first touch: the foot goes out to the ball and gives way with it.
            bool coming = p.DueKind == 3 && p.Due < .12f;
            float t0 = coming ? -p.Due : p.Tap;
            if ((coming ? p.Meet.Y : p.Dribble.Y) < .7f && (coming || p.TouchKind == 3))
                Play(Trap, t0, (coming ? p.DueFoot : p.TouchFoot) == 0, Window(-.12f, .0f, .16f, .38f, t0) * (1 - Ease(2, 4.5f, p.Speed)), .3f, Ease(1, 2.5f, p.Speed));
        }
        switch (p.Contact)
        {
            case Touch.Instep or Touch.Laces when p.Kick is not (Kick.Throw or Kick.Header):
                PlayKick(p);
                break;
            case Touch.Header:
                PlayHeader(p);
                break;
            case var _ when p.Kick == Kick.Throw && t < .7f:
                Play(p.Keeper ? Roll : Throw, t, false, Window(-.42f, -.25f, .4f, .6f, t));
                break;
            case Touch.Chest:
            case Touch.Block when p.Target.Y > .8f:
                Play(Chest, t, id % 2 == 0, Window(-.14f, -.02f, .25f, .5f, t), 1, Ease(1.2f, 3, p.Speed));
                break;
            case Touch.Tackle or Touch.Block when !p.Slide:
                Play(p.Contact == Touch.Block ? Block : p.Take % 2 == 0 ? Lunge : Stab, t + (p.Contact == Touch.Block ? .1f : -.075f), left, Window(p.Contact == Touch.Block ? -.12f : -.05f, .01f, .28f, .5f, t), .5f, Ease(1.2f, 3, p.Speed) * Ease(.06f, .24f, t));
                break;
            case Touch.Tackle:
                Play(p.Take % 2 == 0 ? Hook : Slide, t, left, Window(-.05f, .03f, .92f, 1.12f, t));
                if (t is > 0 and < .62f) footless = 1;
                break;
            case Touch.Save:
                PlaySave(p);
                break;
        }
        if (p.Stumble is >= 0 and < .6f)
        {
            // Staggered, he throws out his arms.
            Stumble.Sample(p.Stumble, layer, id % 2 == 0);
            pose.BlendUpper(layer, .85f * Window(0, .12f, .3f, .6f, p.Stumble), true);
        }
        if (p.Fall is >= -.04f and < 1.95f)
        {
            Play(p.Way switch { Tumble.Roll => Tumbling, Tumble.Back => Topple, _ => Fall }, p.Fall, id % 2 == 0, Window(-.04f, .06f, 1.72f, 1.92f, p.Fall));
            if (p.Fall < 1.4f) footless = 1;
        }
    }

    private void PlaySkill(BodyFrame p)
    {
        bool left = p.Foot == 0;
        float t = p.SkillAge;
        switch (p.Skill)
        {
            case Trick.Stepover: Play(Stepover, t - .24f, left, Window(0, .06f, .56f, .72f, t), .4f); break;
            case Trick.Feint: Play(Feint, t - .22f, left, Window(0, .06f, .46f, .62f, t), .4f); break;
            case Trick.Drag or Trick.Roll: Play(Drag, t - .2f, left, Window(0, .06f, .42f, .6f, t), .4f); break;
            case Trick.Spin: Play(Spin, t - .42f, left, Window(0, .1f, .72f, .95f, t)); break;
            case Trick.FakeShot: Play(Shot, Mathf.Min(t - .34f, -.10f - .3f * Mathf.Max(0, t - .24f)), left, Window(0, .1f, .24f, .42f, t)); break;
        }
    }

    // The clip whose ball contact looks like this strike.
    private static MotionClip KickClip(BodyFrame p) => p.Kick switch
    {
        Kick.Volley or Kick.Punt => p.Target.Y > .45f ? Volley : Shot,
        Kick.Shot => p.Style switch { Style.Finesse => Drive, Style.Power => Blast, Style.Chip => Lob, _ => p.Take % 4 == 0 ? Snap : p.Take % 4 == 1 ? Shot3 : p.Take % 4 == 2 ? Shot2 : Shot },
        Kick.Cross => Drive,
        Kick.Loft => Lob,
        _ => p.Power > .72f ? Drive : Pass
    };

    private void PlayKick(BodyFrame p)
    {
        var clip = KickClip(p);
        float t = p.Age, lead = Mathf.Clamp(p.Duration, .12f, clip == Blast ? .56f : .42f);
        // Running players flow back into their stride sooner.
        float finish = Mathf.Lerp(clip.End, .30f, Ease(2.5f, 6, p.Speed));
        float weight = Window(-lead - .02f, -lead * .45f, finish - .2f, finish, t);
        if (weight <= 0) return;
        bool left = p.Foot == 0;
        shift += Towards(p, StrikeOf(clip, left), .42f) * Window(-lead, -lead * .3f, .06f, .36f, t);
        // Once the ball is away the legs of a running man go on.
        Play(clip, t, left, weight, 1, Ease(1.2f, 3, p.Speed) * Ease(.06f, .26f, t));
    }

    // The horizontal move that brings a clip's contact point to the ball.
    private Vector3 Towards(BodyFrame p, Vector3 point, float limit)
    {
        var d = body.ToLocal(p.Target) - point;
        d.Y = 0;
        return d.LimitLength(limit);
    }

    // Where the ball sits in the body's frame when the clip strikes it.
    private Vector3 StrikeOf(MotionClip clip, bool mirror)
    {
        if (!strikes.TryGetValue((clip, mirror), out var at))
        {
            clip.Sample(0, other, mirror);
            rig.Solve(other);
            at = clip == Header || clip == Nod ? rig.At[Bone.Head] + rig.G[Bone.Head] * new Vector3(0, .12f, -.20f)
                : rig.Toe(mirror ? 0 : 1) + Vector3.Forward * MathGame.R;
            strikes[(clip, mirror)] = at;
        }
        return at;
    }

    private void PlayHeader(BodyFrame p)
    {
        float t = p.Age;
        // Standing reach: a ball below this is nodded with both feet on the ground.
        var clip = p.Target.Y / body.Scale.Y > StrikeOf(Nod, false).Y + .06f ? Header : Nod;
        float weight = Window(-.45f, -.28f, .42f, .62f, t);
        if (weight <= 0) return;
        var strike = StrikeOf(clip, false);
        // Somebody the ball surprises has only the last moment to get up to it.
        float lead = p.Kick == Kick.None ? .12f : .35f, rise = p.Kick == Kick.None ? .13f : .27f;
        shift += Towards(p, strike, .3f) * Window(-lead, -.02f, .05f, .4f, t);
        if (clip == Header)
        {
            // Free flight: the extra or missing height of the jump follows the same parabola as the clip's.
            float air = Mathf.Max(0, 1 - t * t / (t < 0 ? rise * rise : .27f * .27f));
            shift.Y += Mathf.Clamp(p.Target.Y / body.Scale.Y - strike.Y, -.24f, .22f) * air;
            if (t > -rise && t < .27f) footless = 1;
        }
        Play(clip, t, false, weight, 1, Ease(1.2f, 3, p.Speed) * (clip == Header ? 1 - Window(-.36f, -.24f, .22f, .36f, t) : 1));
    }

    private void PlaySave(BodyFrame p)
    {
        // Seconds from the moment his hands are at the ball. A dive or a jump begins earlier, with the push.
        float t = p.Dive != 0 || p.Slide ? p.Age - Stretch : p.Age;
        if (p.Dive == 0)
        {
            // Up with both hands and down again on both feet: free flight around the moment of the catch.
            float air = p.Slide ? Mathf.Max(0, 1 - t * t / (.28f * .28f)) : 0;
            shift.Y += Mathf.Clamp(p.Target.Y - 2.1f, 0, .6f) * air;
            // Two fists for a high ball in a crowd. Otherwise the arms stay out behind a ball he could not hold.
            bool caught = p.Caught || t < 0, fists = !p.Caught && !p.Slide && p.Target.Y > 1.7f;
            var clip = fists ? Punch : p.Slide || p.Target.Y > .75f ? Catch : Gather;
            if (air > 0 || fists && Mathf.Abs(t) < .2f) footless = 1;
            float end = caught ? clip.End : fists ? .5f : .42f;
            Play(clip, caught || fists ? t : Mathf.Min(t, .03f), false, Window(-.2f, -.06f, end - .28f, end, t) * (1 - Ease(2, 4, p.Speed)));
            return;
        }
        // The rise is a little faster than the keyed clip.
        if (t > .55f) t = .55f + (t - .55f) * 1.25f;
        float weight = Window(-Stretch - .04f, -Stretch * .5f, 1.16f, 1.34f, t);
        if (weight <= 0) return;
        bool left = p.Dive < 0;
        bool high = p.Altitude > .5f;
        Play(DiveMid, t, left, weight);
        (high ? DiveHigh : DiveLow).Sample(t, other, left);
        pose.Blend(other, weight * Mathf.Abs(p.Altitude - .5f) * 2);
        if (t is > -.1f and < .62f) footless = 1;
    }
}
