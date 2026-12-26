using Godot;
using FootballSim;

// What somebody says with his arms while his legs do something else: what the referee shows, how a player asks for the ball, rests or celebrates.
internal sealed partial class Athlete
{
    // The sign that shows, how far the arms have come to it, and since when it does.
    private Gesture sign;
    private float raised, signed;
    // The way he points, seen from his body, how fast that turns, and with which arm.
    private float pointed, pointing;
    private int pointer;

    // The same two seconds of a match show the same signs, also in a replay: everything is drawn from the tick. target: where he points.
    private Gesture Manner(Player p, Match m, float speed, float far, float gloom, ref Vector3 target)
    {
        const int span = 200;
        int slot = (m.Tick + p.Id * 53) / span, into = (m.Tick + p.Id * 53) % span;
        uint chance = (uint)(slot * 7919 + p.Id * 104729);
        chance = (chance ^ chance >> 13) * 1274126177 >> 8;
        bool Now(uint of, int ticks) => chance % of == 0 && into < ticks;
        if (gloom >= 0) return gloom > 2.5f && speed < 1.2f && p.Id % 3 != 1 ? p.Id % 3 == 0 ? Gesture.Akimbo : Gesture.Knees : Gesture.None;
        if (action != Touch.None && m.Tick - actionTick < 120 || p.Holding || p.Id == m.Carrier || far < 5) return Gesture.None;
        if (m.State == Phase.Play && !m.Placed)
        {
            bool ours = m.Last / 11 == p.Team;
            // On his way into space, or alone in it, he wants the ball.
            if (ours && m.Carrier >= 0 && far is > 9 and < 38 && !p.Keeper && (p.RunUntil > m.Tick && Now(2, 150) || m.Space(p.Team, p.P) > 6 && p.P.X * m.Direction(p.Team) > -10 && Now(5, 130))) return Gesture.Call;
            // The keeper and the back line sort out who takes whom.
            if (!ours && far > 22 && speed < 3 && Now(9, 140))
            {
                target = Nearest(p, m);
                return Gesture.Point;
            }
            return p.Keeper && far > 45 && Now(6, 120) ? Gesture.Clap : Gesture.None;
        }
        if (m.State is not (Phase.KickOff or Phase.Stopped or Phase.GoalKick or Phase.Corner or Phase.FreeKick or Phase.Throw) && !m.Placed || m.Shooting) return Gesture.None;
        if (still > Settled && !p.Keeper) return ((p.Id + (int)(m.Minute / 9)) % 4) switch { 0 => Gesture.Akimbo, 1 when p.Stamina < .8f => Gesture.Knees, _ => Gesture.None };
        if (speed < 3 && Now(p.Keeper ? 3u : 8u, 150))
        {
            target = Nearest(p, m);
            return Gesture.Point;
        }
        return speed < 3 && Now(7, 130) ? Gesture.Clap : Gesture.None;
    }

    // The opponent nearest to him, whom he shows to the others.
    private static Vector3 Nearest(Player p, Match m)
    {
        Player? best = null;
        for (int i = 11 - p.Team * 11; i < 22 - p.Team * 11; i++)
            if (!m.Players[i].SentOff && MathGame.Dist(m.Players[i].P, p.P) > 3 && (best == null || MathGame.Dist(m.Players[i].P, p.P) < MathGame.Dist(best.P, p.P))) best = m.Players[i];
        return best == null ? default : World(best.P, 1);
    }

    // What the scorer and the others do with their arms once they stand, while no clip moves the whole body.
    private Gesture Glad(BodyFrame p) => (Match.Rejoice)p.Party switch
    {
        Match.Rejoice.Listen => halted < 2.6f ? Gesture.Ear : Gesture.Wide,
        Match.Rejoice.Sky => Gesture.Sky,
        Match.Rejoice.KneeSlide => Gesture.Heart,
        Match.Rejoice.Whirl or Match.Rejoice.Flip => Gesture.Fists,
        Match.Rejoice.Leap => Gesture.Wide,
        // The keeper is alone with his joy at the other end: his fists, a look to the sky, and applause for the others.
        _ when p.Keeper => halted < 2.4f ? Gesture.Fists : halted < 4.4f ? Gesture.Sky : Gesture.Clap,
        // The others jump or dance for a moment, and then each shows it in his own way.
        _ => halted < (id % 5 == 4 ? 0 : 1.9f + id % 3 * .5f) ? Gesture.None : ((id + (int)(halted / 3.2f)) % 3) switch { 0 => Gesture.Fists, 1 => Gesture.Clap, _ => Gesture.Wide }
    };

    private void Sign(BodyFrame p, float dt, bool jump)
    {
        // Hugging and falling need the arms for themselves.
        bool free = clasp[0] + clasp[1] < .1f && seated <= 0 && p.Fall is < 0 or > 2;
        var wants = !free ? Gesture.None : p.Cheer >= 0 && p.Gesture == Gesture.None && id < 22 ? halted > .1f && (p.Party < 0 || Stunted(p)) ? Glad(p) : Gesture.None : p.Gesture;
        if (wants == Gesture.Sit) wants = Gesture.None;
        if (jump) (sign, raised, signed) = (wants, wants == Gesture.None ? 0 : 1, 1);
        // One sign goes before the next one comes.
        else if (wants != sign && raised > 0) raised = Mathf.MoveToward(raised, 0, dt * 4.5f);
        else
        {
            if (wants != sign) (sign, signed) = (wants, 0);
            raised = Mathf.MoveToward(raised, sign == Gesture.None ? 0 : 1, dt * (sign is Gesture.Fold or Gesture.Akimbo or Gesture.Knees ? 1.9f : 3.6f));
        }
        signed += dt;
        if (raised <= 0) return;
        float w = Ease(0, 1, raised);
        if (sign == Gesture.Point && p.Target != Vector3.Zero)
        {
            var to = body.ToLocal(p.Target with { Y = body.Position.Y + 1.2f }) - Vector3.Up * 1.2f;
            float way = Mathf.Atan2(to.X, -to.Z);
            if (raised < .05f) (pointer, pointed, pointing) = (way < 0 ? 0 : 1, way, 0);
            // Not across his own body and not behind his back.
            way = pointer == 0 ? Mathf.Clamp(way, -1.6f, .15f) : Mathf.Clamp(way, -.15f, 1.6f);
            if (jump) (pointed, pointing) = (way, 0);
            else Spring(ref pointed, ref pointing, way, 7, dt);
        }
        int free1 = id % 2, one = sign == Gesture.Point ? pointer : id < 22 ? free1 : 1;
        if (sign is Gesture.Fold or Gesture.Akimbo) rig.Move(new Vector3(free1 == 0 ? .028f : -.028f, -.006f, 0) * w);
        if (sign == Gesture.Knees)
        {
            // He bends over and breathes.
            rig.Turn(Bone.Spine, new Quaternion(Vector3.Right, -w * (.62f + .05f * Mathf.Sin(signed * 4.2f))));
            rig.Turn(Bone.Neck, new Quaternion(Vector3.Right, w * .35f));
        }
        if (sign == Gesture.Sky) rig.Turn(Bone.Neck, new Quaternion(Vector3.Right, w * .45f));
        if (sign == Gesture.Ear) rig.Turn(Bone.Chest, new Quaternion(Vector3.Up, w * (one == 0 ? -.3f : .3f)));
        for (int j = 0; j < 2; j++)
        {
            float side = j == 0 ? -1 : 1;
            var arm = rig.At[Bone.Arm(j)];
            var (chest, hips, head) = (rig.At[Bone.Arm(0)].Lerp(rig.At[Bone.Arm(1)], .5f), rig.At[Bone.Hips], rig.At[Bone.Head]);
            switch (sign)
            {
                case Gesture.Fold:
                    // One hand is tucked in under the other arm, whose hand lies on the upper arm. Solved so that no limb is inside another one or the chest,
                    // whatever the build: the check of the arms in Checks measures it.
                    bool below = j == free1;
                    var (wrist, elbow, fingers) = below ? (new Vector3(-side * .024f, -.225f, -.179f), new Vector3(side * .41f, -1, -.765f), new Vector3(-side * .986f, -.164f, .027f))
                        : (new Vector3(-side * .083f, -.146f, -.191f), new Vector3(side * .487f, -1, -.798f), new Vector3(-side * .964f, .265f, -.04f));
                    var upright = rig.G[Bone.Chest];
                    rig.LayHand(j, chest + upright * wrist * ((rig.Upper + rig.Lower) / .519f), upright * elbow, upright * fingers, upright * Vector3.Back, w);
                    break;
                case Gesture.Akimbo:
                    rig.LayHand(j, hips + new Vector3(side * .215f, .115f, .035f), new(side, 0, .9f), new(-side * .35f, -.55f, -.8f), Vector3.Left * side, w);
                    break;
                case Gesture.Fists:
                    // Twice a second they come down from beside the head to the chest, hard at first and weaker each time.
                    float beat = Mathf.PosMod(signed * 2, 1), up = 1 - Ease(0, .35f, beat) + Ease(.45f, 1, beat), force = Mathf.Exp(-signed * .25f);
                    rig.LayHand(j, arm + new Vector3(side * .03f, -.13f + .22f * up * force, -.25f), new(side, -.8f, .1f), new(-side * .25f, 1, -.25f), new(-side * .5f, 0, 1), w, true);
                    break;
                case Gesture.Clap:
                    // Above the chest, apart and together until palm meets palm. The fingers are bent inwards a little, so the hands lean apart by as much.
                    float open = Mathf.Abs(Mathf.Sin(signed * 9.5f)) * Ease(0, .25f, signed);
                    rig.LayHand(j, chest + new Vector3(side * (.038f + .17f * open), -.06f, -.34f), new(side, -.9f, .1f), new(side * .07f, .75f, -.65f), Vector3.Left * side, w);
                    break;
                case Gesture.Knees:
                    var knee = rig.At[Bone.Leg(j)];
                    rig.LayHand(j, knee + new Vector3(side * .02f, .10f, -.07f), new(side, .1f, .5f), new(side * .1f, -1, -.35f), Vector3.Back, w);
                    break;
                case Gesture.Sky:
                    rig.LayHand(j, arm + new Vector3(side * .14f, .44f, -.14f), new(side, .2f, -.2f), new(side * .06f, 1, -.05f), Vector3.Forward, w, true);
                    break;
                case Gesture.Wide:
                    // What a goal: the arms low and wide, the palms to the crowd.
                    rig.LayHand(j, arm + new Vector3(side * .44f, -.20f + .03f * Mathf.Sin(signed * 3), -.20f), new(side * .3f, -1, .3f), new(side, .12f, -.3f), Vector3.Forward, w, true);
                    break;
                case Gesture.Advantage:
                    // Both arms sweep forward, palms up: play on.
                    float sweep = .5f + .5f * Mathf.Sin(Mathf.Min(signed * 5, 1.3f));
                    rig.LayHand(j, arm + new Vector3(side * .05f, -.34f + .30f * sweep, -.22f - .34f * sweep), new(side, -.8f, .3f), new(0, .15f, -1), Vector3.Up, w);
                    break;
                case Gesture.Heart when j == 1:
                    // The fist on the badge.
                    float knock = Mathf.Abs(Mathf.Sin(signed * 6)) * Mathf.Exp(-signed * .3f);
                    rig.LayHand(j, chest + new Vector3(-.10f, -.13f, -.20f - .10f * knock), new(1, -.5f, 0), new(-1, .25f, .1f), Vector3.Back, w);
                    break;
                case Gesture.Ear when j == one:
                    rig.LayHand(j, head + new Vector3(side * .125f, .05f, -.03f), new(side, .1f, -.3f), new(side * .1f, .8f, .5f), Vector3.Forward, w, true);
                    break;
                case Gesture.Call when j == one:
                    rig.LayHand(j, arm + new Vector3(side * (.12f + .05f * Mathf.Sin(signed * 6)), .42f, -.14f), new(side, .1f, -.2f), new(side * .1f, 1, 0), Vector3.Forward, w, true);
                    break;
                case Gesture.Point when j == one:
                {
                    var way = new Vector3(Mathf.Sin(pointed), 0, -Mathf.Cos(pointed));
                    rig.LayHand(j, arm + way * .47f + Vector3.Up * .01f, new(side, -.7f, .2f), way with { Y = .06f }, new(-side * .7f, -.6f, 0), w, true);
                    break;
                }
                case Gesture.YellowCard or Gesture.RedCard or Gesture.Flag when j == 1:
                    rig.ReachHand(1, rig.At[Bone.Hand(1)].Lerp(arm + new Vector3(.10f, .52f, -.10f), w));
                    break;
            }
        }
    }

    // Whether the scorer has done what he had in mind, so that his arms are his own again.
    private bool Stunted(BodyFrame p) => (Match.Rejoice)p.Party switch
    {
        Match.Rejoice.Whirl => halted > Whirl.End - Whirl.Start,
        Match.Rejoice.Flip => halted > Flip.End - Flip.Start,
        Match.Rejoice.Leap => halted > Leap.End - Leap.Start,
        Match.Rejoice.KneeSlide => p.Cheer > 4.5f,
        _ => true
    };
}
