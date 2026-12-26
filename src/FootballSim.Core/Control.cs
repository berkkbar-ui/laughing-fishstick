using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // One pending edge per controller, consumed on a valid contact or switch.
    public struct ActionBuffer
    {
        public const int Lifetime = 18;
        public Act Pending { get; private set; }
        public int Remaining { get; private set; }
        public void Queue(Act action)
        {
            Pending = action;
            Remaining = Lifetime;
        }

        // A kick stays pending until it is played, a word to a team-mate is heard at once.
        public Act Read(bool available)
        {
            if (Remaining == 0) return Act.None;
            var action = Pending;
            if (--Remaining == 0 || (available && action is Act.Switch or Act.Support)) Clear();
            return available ? action : Act.None;
        }

        public void Clear() => this = default;
    }

    public sealed partial class Match
    {
        // Last records touch attribution, Carrier tracks the player in possession (the ball may roll between touches).
        public int Carrier { get; private set; } = -1;

        // Scenario and test setup: hand the ball to a player where it lies.
        public void GiveBall(int id)
        {
            Carrier = id;
            Last = id;
            Receiver = passer = shooter = -1;
            setPiece = false;
            if (id >= 0) { Players[id].TouchTick = Tick; Selected[id / 11] = id; }
        }

        // Scenario and test setup: begin a set piece, a penalty or a shootout.
        public void Stage(Phase kind, int team, V spot)
        {
            if (kind is not (Phase.Penalty or Phase.Shootout)) { Restart(kind, team, spot); return; }
            State = kind;
            penaltyTeam = team;
            SetPenalty();
        }

        // Sets the ball loose as if Last had just played it, for staged situations. The keeper takes a shot for what it is.
        public void Release(Ball ball, bool shot = false)
        {
            Carrier = Receiver = passer = -1;
            setPiece = false;
            shooter = shot ? Last : -1;
            shotTick = Tick;
            Ball = ball;
        }

        // Individual dribble touches. The ball rolls freely between touches; each touch is made by the foot that is
        // swinging forward at that moment and sends the ball to where the player will be at the next touch.
        void Dribble(Player p, Command order)
        {
            float dist = Dist(Ball.P, p.P);
            // Heavy touch or the ball got away: possession is lost and the ball becomes loose.
            if (dist > (p.TouchKind == 2 ? 7.5f : 3.2f) || Ball.H > 1.2f)
            {
                Carrier = -1;
                Ball.Step();
                Loose();
                return;
            }
            var thief = dist > .7f ? Poacher(p, dist) : null;
            if (thief != null)
            {
                Carrier = -1;
                Ball.Step();
                Receive(thief, orders[thief.Id], Human(thief));
                Teams[thief.Team].Interceptions++;
                return;
            }
            Ball.Step();
            p.Shield = Shielding(p, order.Jockey);
            Tap(p, order);
        }

        // An opponent closer to a ball that has left the carrier's feet nicks it.
        Player? Poacher(Player p, float dist)
        {
            for (int i = 0; i < 22; i++)
            {
                var o = Players[i];
                if (o.SentOff || o.Team == p.Team || o.Cooldown > 0 || o.Slide != 0 || o.Kicking(Tick)) continue;
                float gap = V.DistanceSquared(o.P, Ball.P);
                if (gap < .2f && gap < dist * dist) return o;
            }
            return null;
        }

        // How hard the carrier shields the ball (0 to 1): of his own accord from an opponent close behind him, on purpose from
        // one on any side.
        float Shielding(Player p, bool wanted)
        {
            float shield = 0;
            for (int i = 0; i < 22; i++)
            {
                var opponent = Players[i];
                if (opponent.Team == p.Team || opponent.SentOff) continue;
                V gap = opponent.P - p.P;
                if (gap.LengthSquared() < 3.24f && (wanted || V.Dot(gap, p.Face) < -.22f))
                    shield = Max(shield, 1 - Len(gap) / 1.8f);
            }
            return shield;
        }

        // Shielding on the spot he puts his body between the nearest opponent and the ball.
        void TurnAway(Player p, V move)
        {
            var foe = Nearest(p, 2.2f);
            if (foe == null || Len(move) > .35f) return;
            V away = Unit(p.P - foe.P);
            // Half turned, so that he leans on him with a shoulder.
            float side = Cross2(p.Face, away) >= 0 ? -1 : 1;
            FaceTowards(p, Rotate(away, side * .5f), 5);
        }

        // The nearest opponent on his feet within a distance.
        Player? Nearest(Player p, float within)
        {
            Player? best = null;
            for (int i = (1 - p.Team) * 11; i < (1 - p.Team) * 11 + 11; i++)
            {
                var o = Players[i];
                float d = Dist(o.P, p.P);
                if (o.SentOff || o.Grounded(Tick) || d >= within) continue;
                within = d;
                best = o;
            }
            return best;
        }

        // Asked for a long touch: the next time his foot gets to the ball he pushes it that way.
        void KnockOn(Player p, V way)
        {
            if (Carrier != p.Id || p.Holding || setPiece) return;
            (p.PushUntil, p.PushWay) = (Tick + 48, way == default ? p.Face : Unit(way));
        }

        // How far a touch on the run strays.
        static float Loose(Player p) => Max(.02f, 1 - p.Rate(Stat.Dribbling));

        // Past an opponent or into space, to be run after.
        void Push(Player p)
        {
            V way = p.PushWay;
            p.PushUntil = -1;
            Ball.Velocity = Rotate(way, Loose(p) * (Rand() - .5f) * .3f) * Math.Clamp(6.5f + .55f * V.Dot(p.Velocity, way), 6.5f, 11);
            Ball.Lift = 0;
            p.TouchTick = Tick;
            p.TouchFoot = TapFoot(p, Ball.P - p.P, Len(p.Velocity));
            p.TouchKind = 2;
            Teams[p.Team].Dribbles++;
        }

        // How far a foot is, in strides, from the last part of its swing, where it meets a ball in front of the body.
        // One that has landed carries him and counts as further off.
        static float OffSwing(Player p, int foot)
        {
            float phase = p.FootPhase(foot);
            return phase < .4f ? 3 * (phase + .1f) : Abs(phase - .9f);
        }

        // The touching foot: the one swinging forward, and of two alike the one on the ball's side.
        static int TapFoot(Player p, V rel, float speed)
        {
            int near = Cross2(p.Face, rel) > 0 ? 0 : 1;
            return speed < 1.2f || OffSwing(p, near) < OffSwing(p, 1 - near) + .06f ? near : 1 - near;
        }

        // Where a man on the ball will be after a time running a new way: as far along it as his legs carry him, and still drifting off
        // it by what they have to brake of the old one.
        static V Carried(Player p, V heading, float time, bool sprint)
        {
            float along = V.Dot(p.Velocity, heading);
            V aside = p.Velocity - heading * along;
            return p.P + heading * Min(p.Reach(Max(0, along), time), (sprint ? p.Pace * .92f : Jog * .9f) * time) + aside * Min(time, Len(aside) / (2 * Studs));
        }

        // Touch the ball if it is due: it has fallen behind the lead the run needs, drifted wide, or the run changes.
        void Tap(Player p, Command order)
        {
            V rel = Ball.P - p.P;
            float dist = Len(rel), speed = Len(p.Velocity);
            if (Tick < p.PushUntil && dist < .95f && Tick - p.TouchTick >= 8) { Push(p); return; }
            V want = order.Move.LengthSquared() > .01f ? Unit(order.Move) : default;
            bool moving = want != default;
            bool close = order.Jockey || speed < 2.4f || p.Shield > .3f;
            bool knock = order.Sprint && speed > 5.5f && moving && Space(p.Team, p.P + want * 6) > 5.5f
                && Tick - p.TouchTick > 50 && !close;
            V heading = moving ? want : speed > .5f ? Unit(p.Velocity) : p.Face;
            // Shielding on the spot the ball goes to the far side of the body.
            bool guard = false;
            if (order.Jockey && Len(order.Move) < .35f && Nearest(p, 2.2f) is Player foe) (guard, heading) = (true, Unit(p.P - foe.P));
            // Never dribble into your own goal mouth: near your own line the touch goes across.
            int own = -Direction(p.Team);
            if (p.P.X * own > End - 8 && Abs(p.P.Y) < 12 && heading.X * own > .3f)
                heading = Unit(new V(0, p.P.Y >= 0 ? 1 : -1) + new V(-own * .3f, 0));
            // Under pressure the ball is kept nearer the boot: touches shorten as the nearest opponent closes in.
            float near = Max(0, 1 - (Space(p.Team, p.P) - 1) / 4);
            float lead = (close ? .5f : .55f + .1f * speed * (1 - .7f * near)) * (1 - .08f * p.Is(Stat.Dribbling));

            bool behind = V.Dot(rel, heading) < lead * .45f && speed > .6f;
            bool astray = Abs(Cross2(heading, rel)) > .42f;
            bool stopped = !moving && speed < .6f && dist > .62f;
            bool cut = moving && Ball.Velocity.LengthSquared() > .3f && V.Dot(Unit(Ball.Velocity), want) < .6f && dist < .9f;
            bool due = guard && V.Dot(rel, heading) < .15f || behind || astray || stopped || cut || knock && dist < .9f;
            if (!due || Tick - p.TouchTick < 8 || dist > .95f) return;
            // A runner touches the ball in his stride. Only a turn, or a ball about to be lost, cannot wait for the foot to come forward.
            bool urgent = guard || cut || stopped || V.Dot(rel, heading) < .25f || Abs(Cross2(heading, rel)) > .6f || dist > .8f;
            if (speed > 1.5f && !urgent && Min(OffSwing(p, 0), OffSwing(p, 1)) > .1f) return;

            // The touch is weighted for the speed the carrier will have along the new heading, not his current speed:
            // a sharp turn is a soft cut or drag-back that the body can follow.
            float along = Max(0, V.Dot(p.Velocity, heading));
            bool turning = moving && along < speed * .5f && speed > 1.5f;
            if (turning) { close = true; knock = false; }
            float pressure = Max(0, 1 - Space(p.Team, p.P) / 3.5f);
            float sloppy = Loose(p) * (.6f + pressure) * (order.Sprint ? 1.4f : .8f) * (Rand() - .5f) * .25f;
            if (turning)
                // The ball is rolled gently onto the new line for the body to follow.
                Ball.Velocity = Rotate(heading, sloppy) * Math.Clamp(1.4f + .5f * Max(0, V.Dot(rel, heading)), 1.2f, 2.6f);
            else
            {
                float interval = knock ? 1.0f : close ? .34f : Math.Clamp(2 * StepLength(Max(speed, 1)) / Max(speed, 1), .45f, .72f) * (1 - .35f * near);
                // Knock-on: pushed about two metres beyond where the sprinter will be a second later.
                if (knock) lead = 1.4f + .08f * Min(Space(p.Team, p.P + want * 6), 12);
                V goal = !moving && speed < .6f ? p.P + (guard ? heading * .5f : p.Face * .4f)
                    : (knock ? p.P + heading * (along * interval) : Carried(p, heading, moving ? interval : 0, order.Sprint)) + heading * lead;
                V move = goal - Ball.P;
                Ball.Velocity = Rotate(Unit(move), sloppy) * Min(Len(move) / interval + .5f * 1.6f * interval, knock ? 11 : 10);
            }
            Ball.Lift = 0;
            Ball.Spin *= .5f;
            p.TouchTick = Tick;
            p.TouchFoot = TapFoot(p, rel, speed);
            p.TouchKind = knock ? 2 : close ? 0 : 1;
            if (knock) Teams[p.Team].Dribbles++;
        }

        // A keeper (or throw-in taker) holding the ball.
        void HoldBall(Player p)
        {
            Ball.P = p.P + p.Face * (p.Keeper ? .28f : .25f);
            Ball.H = p.Keeper ? 1.05f : 2.0f;
            Ball.Velocity = p.Velocity;
            Ball.Lift = Ball.Spin = Ball.Top = 0;
        }

        // Take the ball into the hands. A CPU keeper then looks up for the settle time plus a random part (ticks).
        void Catch(Player k, int settle, int random)
        {
            Teams[k.Team].Catches++;
            k.Holding = true;
            k.HoldTick = Tick;
            Carrier = k.Id;
            k.Decision = Tick + settle + (int)(Rand() * random);
            HoldBall(k);
        }

        // Ticks a keeper may hold the ball (six seconds).
        public const int HoldLimit = 720;

        void HoldStep(Player p, Command order, bool human)
        {
            // A human who has not released the ball has it punted upfield, started early enough to leave in time.
            // Every other release has a shorter wind-up, so a late press still beats the limit.
            if (human && p.Keeper && Tick - p.HoldTick >= HoldLimit - WindUp(Kick.Punt, 1))
                order = new Command { Action = Act.Shoot, Power = 1, Move = new V(Direction(p.Team), 0) };
            if (human && p.Keeper && order.Action == Act.Through)
            {
                // Down at his feet, to play on.
                p.Holding = false;
                Ball.P = p.P + p.Face * .55f;
                Ball.H = R;
                p.TouchTick = Tick;
                return;
            }
            if (order.Action is >= Act.Pass and <= Act.Shoot)
            {
                RequestKick(p, order, human);
                if (p.Kicking(Tick)) { KickMotion(p, order); return; }
            }
            // Keepers may walk with the ball, throw-in takers a few steps along the line.
            if (!p.Keeper)
            {
                float step = human ? order.Move.X * .26f : 0;
                order = new Command { Move = new V((p.P.X - throwSpot) * step > 0 && Abs(p.P.X - throwSpot) > 4 ? 0 : step, 0) };
            }
            order.Sprint = false;
            p.Move(order, Ball.P, p.Keeper);
            // Release within six seconds.
            if (!human && Tick >= p.Decision + 600) p.Decision = Tick;
        }

        // In possession the switch button sends the best-placed team-mate on a run in behind.
        void CallRun(int team)
        {
            int dir = Direction(team);
            float line = Line(team);
            Player? best = null;
            float bestScore = float.MinValue;
            for (int i = 0; i < 22; i++)
            {
                var q = Players[i];
                if (q.SentOff || q.Team != team || q.Keeper || q.Id == Carrier || q.RunUntil > Tick) continue;
                float ax = q.P.X * dir;
                float score = ax * .8f + Min(10, Space(team, q.P + new V(dir * 8, 0))) * 2 - Abs(q.P.Y) * .1f;
                if (score > bestScore) { bestScore = score; best = q; }
            }
            if (best == null) return;
            float y = Math.Clamp(best.P.Y * .7f, -24, 24);
            best.Dart(new V(dir * Min(End - 6, Max(line + 9, best.P.X * dir + 14)), y), Tick + 200);
            Teams[team].Runs++;
        }

        // Whom a kick would find if it were played now.
        public int PreviewTarget(int id, V aim, float power = .34f, Assist assist = Assist.Assisted, Act act = Act.Pass)
        {
            if (id < 0 || id >= Players.Length || (id != Carrier && id != Last) || assist == Assist.Manual) return -1;
            int target = Choose(Players[id], aim, true, power, act);
            return target >= 0 && InStickLine(target, aim, assist) ? target : -1;
        }
    }
}
