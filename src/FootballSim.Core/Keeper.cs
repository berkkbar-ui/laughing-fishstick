using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Goalkeeping. Between shots he narrows the angle, sweeps behind his defence, comes for crosses and closes down a lone
    // attacker. When one is struck he reads it after a reaction time, then stands, jumps or dives to meet it with his hands.
    // Every save records where the hands met the ball, so that the picture can put them there.
    public sealed partial class Match
    {
        public const int DiveTicks = 42;
        // Hands stay inside these heights: rolling on the turf, and fingertips over the bar.
        const float LowHands = .15f, HighHands = 2.5f, JumpHands = 2.75f;

        // Ticks from the strike to the first movement: 0.16 to 0.28 s by level, longer if he was still moving when it came.
        // Face to face with the striker he does not wait to read it but spreads himself as the foot comes through.
        int ReactionTicks(Player k) => (int)((Level[k.Team] switch { 0 => 34, 1 => 28, 2 => 23, _ => 19 } - 4 * k.Is(Stat.Reading) - (k.Has(Talent.Cat) && Ball.Lift < 3 ? 3 : 0))
            / (keeperGap < 5 ? 2 : 1) + Min(4, keeperPace) * 2);
        // The keeper's speed and his distance from the ball at the latest strike at his goal.
        float keeperPace, keeperGap;

        // How far his hands are from his hips along the dive, by its age in ticks: 1.4 m at full stretch for a man of 1.88 m.
        static float DiveReach(Player k, int age) => .4f + Math.Clamp(age / 24f, 0, 1) * (2 - Math.Clamp(age / 24f, 0, 1)) * (1 + .09f * k.Is(Stat.Reach));
        public static float DiveHandHeight(Player k, int age) =>
            1.25f + (Math.Clamp(k.DiveH, LowHands, k.DiveDir == default ? JumpHands : HighHands) - 1.25f) * Math.Clamp(age / 18f, 0, 1);
        public static V DiveHands(Player k, int age) => k.P + (k.DiveDir == default ? k.Face * .2f : k.DiveDir * DiveReach(k, age));

        // Where to stand, thought over with the rest of the team every tenth tick.
        void Guard(Player k, V goal, bool attack, V lead)
        {
            int team = k.Team, dir = Direction(team);
            V b = Ball.P;
            float dist = Dist(goal, b), depth = End + b.X * dir;
            k.Rushing = false;
            var foe = Carrier >= 0 && Carrier / 11 != team ? Players[Carrier] : null;
            if (shooter >= 0 && b.X * dir < 0 && Ball.Velocity.X * dir < 0 && Tick - shotTick < 240)
            {
                // Hold until the shot has been read. After that KeeperReact has the say.
                if (Tick - shotTick < ReactionTicks(k)) k.Target = k.P;
                return;
            }
            // Set the feet for a strike that is coming.
            if (!attack && foe != null && foe.Kicking(Tick) && foe.KickKind is Kick.Shot or Kick.Volley or Kick.Header && dist < 32)
            {
                k.Target = k.P;
                return;
            }
            // On the line that halves the angle to the posts, further out the further the ball is.
            V angle = Unit(Unit(b - goal - new V(0, Post)) + Unit(b - goal + new V(0, Post)));
            float off = dist > 38 ? Min(6 + (dist - 38) * .26f, 15) : Math.Clamp(dist * (.13f + .012f * Level[team]), .9f, 6);
            // With the ball far away a keeper who plays off his line covers the space behind a high defence.
            if (k.Role == Role.OffHisLine && dist > 38) off = Min(off * 1.5f, 22);
            // A poor judge of angles strays from that line towards the middle of the goal, where he feels safe.
            float stray = Math.Clamp(.1f - .1f * k.Is(Stat.Angles), 0, .4f);
            k.Target = goal + Unit(angle * (1 - stray) + new V(dir * stray, 0)) * (off * (1 - stray));
            // The near post is his when the ball is beside the goal.
            if (depth < 7 && Abs(b.Y) > 6) k.Target = new V(-dir * (End - .8f), Sign(b.Y) * (Post - .8f));
            if (Dead) return;
            if (attack)
            {
                if (Receiver == k.Id) k.Target = ReceivePoint(k, Len(Ball.Velocity));
                else if (Carrier < 0 && Last / 11 == team && dist < 15) k.Target = lead;
                return;
            }
            if (Tick <= sides[team].CalledOut && dist < 34)
            {
                k.Rushing = true;
                k.Target = lead;
            }
            else if (Carrier < 0 && shooter < 0 && Claimable(k, goal, out V meet))
            {
                k.Rushing = true;
                k.Target = meet;
            }
            else if (foe != null && dist < 23 && Alone(foe, goal))
            {
                // Close him down and stand tall two strides away, but no further out than he can still guard the goal from:
                // nearer the line when the attacker has a team-mate to square it to.
                float brave = Min(dist - 2.4f, Outlet(foe, goal) ? 4.5f : 9);
                k.Rushing = Dist(k.P, goal) < brave - 1;
                k.Target = Dist(k.P, b) > 2.4f ? goal + Unit(b - goal) * brave : k.P;
            }
        }

        // The first point on the ball's way at which he gets his hands to it before any opponent plays it.
        bool Claimable(Player k, V goal, out V meet)
        {
            int team = k.Team;
            var b = Ball;
            meet = default;
            for (int tick = 0; tick <= 200; tick += 8)
            {
                if (tick > 0) for (int j = 0; j < 8; j++) b.Step();
                if (Abs(b.P.X) > End) return false;
                float range = b.H > 1 ? 6 + 1.5f * Level[team] + 2 * k.Is(Stat.Command) : k.Role == Role.OffHisLine ? 21 : 17;
                if (b.H > JumpHands || Dist(b.P, goal) > range || Abs(b.P.Y) > 19) continue;
                float mine = Arrive(k, b.P, .8f, .05f), when = tick * Dt;
                if (mine > when) continue;
                for (int i = (1 - team) * 11 + 1; i < (1 - team) * 11 + 11; i++)
                {
                    var o = Players[i];
                    if (!o.SentOff && b.H < 2.3f && Arrive(o, b.P, .6f, .1f) < Max(when, mine) + .12f) return false;
                }
                meet = b.P;
                return true;
            }
            return false;
        }

        // Somebody else near the goal who is free to finish.
        bool Outlet(Player foe, V goal)
        {
            for (int i = foe.Team * 11 + 1; i < foe.Team * 11 + 11; i++)
            {
                var q = Players[i];
                if (i != foe.Id && !q.SentOff && Dist(q.P, goal) < 20 && Abs(q.P.Y) < 14 && Space(foe.Team, q.P) > 1.8f) return true;
            }
            return false;
        }

        // Clean through: no defender is in the way or about to be.
        bool Alone(Player foe, V goal)
        {
            V way = goal - foe.P;
            float far = Len(way);
            way /= Max(.1f, far);
            for (int i = (1 - foe.Team) * 11 + 1; i < (1 - foe.Team) * 11 + 11; i++)
            {
                var d = Players[i];
                V gap = d.P + d.Velocity * .3f - foe.P;
                float along = V.Dot(gap, way);
                if (!d.SentOff && along > -.5f && along < far && Abs(Cross2(way, gap)) < 1.2f + along * .3f) return false;
            }
            return true;
        }

        // Every tick on his feet: go down at an attacker's boots, or answer a shot.
        void KeeperReact(Player k)
        {
            int g = -Direction(k.Team);
            if (shooter < 0 && Carrier < 0 && Tick % 4 == 0 && Goalbound(g))
            {
                // A deflection or a stray touch is as good as a shot.
                shooter = Last;
                shotTick = Tick;
                keeperPace = Len(k.Velocity);
                keeperGap = Dist(k.P, Ball.P);
            }
            if (shooter < 0)
            {
                Smother(k);
                return;
            }
            if (Ball.Velocity.X * g < 0 || Last != shooter || k.DiveFor == shotTick || Tick - shotTick < ReactionTicks(k)) return;
            // Where the ball passes him.
            var b = Ball;
            int t = 0;
            while (t < 150 && (b.P.X - k.P.X) * g < 0) { b.Step(); t++; }
            if (t >= 150) { k.DiveFor = shotTick; return; }
            float across = b.P.Y - k.P.Y;
            // Clearly wide or high: watch it go.
            var e = b;
            for (int u = 0; u < 90 && Abs(e.P.X) < End; u++) e.Step();
            if ((Abs(e.P.Y) > Post + .35f || e.H > Bar + .3f) && Abs(across) > .9f) { k.DiveFor = shotTick; return; }
            bool central = Abs(across) < .45f, high = b.H > 1.95f;
            // Too early to leave the ground: the hands should be at full stretch as the ball arrives. For a far corner he goes sooner.
            if (t > (central ? 24 : Math.Clamp(15 * Abs(across), 30, 40)) && (!central || high))
            {
                // Meanwhile he moves across to where it will come, and back under one that is dropping behind him.
                k.Target = new V(b.H > 2.4f ? g * (End - .6f) : k.P.X, Math.Clamp(b.P.Y, -Post, Post));
                return;
            }
            k.DiveFor = shotTick;
            if (central && !high)
            {
                // Step behind it: the hands and body do the rest (see Loose).
                k.Target = new V(k.P.X, b.P.Y);
                return;
            }
            k.Face = new V(-g, 0);
            if (central)
            {
                k.Velocity *= .3f;
                GoDown(k, default, b.H, 30);
                return;
            }
            // He pushes off sideways at up to 3.8 m/s, more or less.
            float need = Max(0, Abs(across) - DiveReach(k, t) * .85f);
            float push = Math.Clamp(need / Max(t * Dt, .12f) + .35f, 1.5f, 3.8f * (1 + .14f * k.Is(Stat.Spring)));
            k.Velocity = new V(k.Velocity.X * .3f, Sign(across) * push);
            GoDown(k, new V(0, Sign(across)), b.H, DiveTicks);
        }

        // Whether a loose ball left alone goes into the goal at this end within a second and a half.
        bool Goalbound(int end)
        {
            if (Ball.Velocity.X * end < 3 || Ball.P.X * end < 25) return false;
            // A team-mate's pass is his to take with his feet.
            if (Direction(Last / 11) != end && Players[Last].Contact == Touch.Instep) return false;
            var b = Ball;
            for (int i = 0; i < 180; i++)
            {
                b.Step();
                if (b.P.X * end >= End) return b.InMouth || Abs(b.P.Y) < Post && b.H < Bar;
            }
            return false;
        }

        // Spread himself at the feet of an attacker whose ball has run a little too far.
        void Smother(Player k)
        {
            if (Last / 11 == k.Team || Ball.H > .6f || !Hands(k)) return;
            V to = Ball.P + Ball.Velocity * .1f - k.P;
            float far = Len(to);
            if (far is < .7f or > 1.9f) return;
            bool loose = Carrier < 0;
            float exposed = loose ? 9 : Dist(Ball.P, Players[Carrier].P);
            if (loose ? Space(k.Team, Ball.P) > 2.5f : exposed < .55f || Rand() > .05f + .05f * Level[k.Team]) return;
            V way = to / far;
            // On his side, chest towards the attacker.
            V chest = Left(way);
            k.Face = chest.X * Direction(k.Team) >= 0 ? chest : -chest;
            k.Velocity = way * 3;
            GoDown(k, way, .15f, DiveTicks);
        }

        void GoDown(Player k, V way, float height, int ticks)
        {
            k.Slide = ticks;
            k.DiveTick = Tick;
            k.DiveDir = way;
            k.DiveH = height;
            k.TackleTick = -1000;
            Teams[k.Team].Dives++;
        }

        void DiveStep(Player k)
        {
            k.Slide--;
            int age = Tick - k.DiveTick;
            bool jump = k.DiveDir == default;
            k.Velocity *= 1 - 2.4f * Dt;
            k.P += k.Velocity * Dt;
            k.P.X = Math.Clamp(k.P.X, -End - 1, End + 1);
            k.P.Y = Math.Clamp(k.P.Y, -Side, Side);
            if (k.Slide == 0) { k.Cooldown = jump ? 6 : (int)(30 * (1 - .3f * k.Is(Stat.Recovery))); k.Down = jump ? 0 : (int)(40 * (1 - .3f * k.Is(Stat.Recovery))); return; }
            if (State is not (Phase.Play or Phase.Penalty or Phase.Shootout) || Last == k.Id || Carrier >= 0 && Carrier / 11 == k.Team || Carrier >= 0 && Players[Carrier].Holding) return;
            V hands = DiveHands(k, age);
            float height = DiveHandHeight(k, age);
            bool reached = V.DistanceSquared(hands, Ball.P) < .28f * .28f && Abs(Ball.H - height) < .45f;
            // Forearms and chest stop what comes between the hands and the root.
            V mid = (hands + k.P) * .5f;
            if (!reached && (V.DistanceSquared(mid, Ball.P) >= .25f * .25f || Ball.H >= Max(height, .6f) + .25f)) return;
            float speed = Len(Ball.Velocity), stretch = jump ? .2f : Math.Clamp(Dist(Ball.P, k.P) / 1.8f, 0, 1);
            bool hold = speed < 20.3f + 2.5f * k.Is(Stat.Catching) && stretch < .65f && Rand() < .8f + .14f * k.Is(Stat.Catching);
            Save(k, hold, reached ? hands : mid, reached ? height : Max(height, .6f));
        }

        // A standing keeper takes the ball in both hands, unless it is struck too hard or there is a crowd around him.
        void Gather(Player k, float speed)
        {
            int crowd = 0;
            for (int i = (1 - k.Team) * 11 + 1; i < (1 - k.Team) * 11 + 11; i++)
                if (!Players[i].SentOff && V.DistanceSquared(Players[i].P, k.P) < 2.6f) crowd++;
            bool hold = (speed < 22 + 3 * k.Is(Stat.Catching) || Rand() < .4f) && (Ball.H < 1.3f || crowd < 2);
            Save(k, hold, k.P + Limit(Ball.P - k.P, .95f), Math.Clamp(Ball.H, .2f, 2.3f));
        }

        // The hands are on the ball: caught, or pushed away from goal towards the nearer side.
        void Save(Player k, bool hold, V hands, float height)
        {
            var stats = Teams[k.Team];
            float speed = Len(Ball.Velocity);
            Contacted?.Invoke(new ContactEvent(Tick, k.Id, Kick.None, true, hands, height, Ball.P, Ball.H, k.Face, Unit(Ball.Velocity), -1));
            if (shooter >= 0)
            {
                stats.Saves++;
                Tell(Moment.Save, k.Id, shooter);
            }
            k.SaveTick = k.LastAction = Tick;
            k.Contact = Touch.Save;
            k.SaveX = Ball.P.X;
            k.SaveY = Ball.P.Y;
            k.SaveH = Ball.H;
            k.SaveCatch = hold;
            float lateral = Cross2(k.Face, Ball.P - k.P);
            k.SaveHands = hold || Abs(lateral) < 1.1f ? 3 : lateral > 0 ? 1 : 2;
            Last = k.Id;
            Carrier = shooter = passer = Receiver = -1;
            if (hold)
            {
                k.Cooldown = 0;
                Catch(k, 150, 110);
                return;
            }
            stats.Parries++;
            int g = -Direction(k.Team);
            k.Cooldown = Math.Max(k.Cooldown, 18);
            Ball.Spin = Ball.Top = 0;
            if (Ball.H > 1.95f && (k.P.X * g > End - 2.5f) && Rand() < .7f)
            {
                // Fingertips over the bar.
                Ball.Velocity = new V(g * 2.5f, Ball.Velocity.Y * .3f);
                Ball.Lift = 4.2f;
                Ball.H = Max(Ball.H, 2.25f);
                return;
            }
            float side = Abs(Ball.P.Y - k.P.Y) > .1f ? Sign(Ball.P.Y - k.P.Y) : Rand() < .5f ? -1 : 1;
            // Turned round the post when he is near his line, otherwise out to the side.
            float ahead = k.P.X * g > End - 3.5f && Abs(Ball.P.Y) > 1.2f && Rand() < .6f + .2f * k.Is(Stat.Parrying) ? -.7f : (.3f + .6f * Rand()) * (1 - .5f * k.Is(Stat.Parrying));
            Ball.Velocity = Unit(new V(-g * ahead, side)) * Math.Clamp(speed * .42f, 6, 12);
            Ball.Lift = Ball.H > 1.4f ? 3.5f + Rand() : 1.5f + 2 * Rand();
        }
    }
}
