using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    public enum Act
    {
        None,
        Pass,
        Through,
        Loft,
        Cross,
        Shoot,
        Tackle,
        Switch,
        Slide,
        // Asks the nearest team-mate to come short for the ball.
        Support
    }

    // How a kick button is modified. Shots: finesse, low driven, power or chip. Passes: driven (threaded for a
    // through ball), or chipped (a lofted through ball). Crosses: low, or along the ground.
    public enum Style : byte
    {
        Normal,
        Finesse,
        Low,
        Power,
        Chip,
        Driven,
        Ground
    }

    // Skill moves on the ball (see Skills.cs).
    public enum Trick : byte
    {
        None,
        Stepover,
        Feint,
        Roll,
        Drag,
        Spin,
        FakeShot,
        // Pushes the ball a long way ahead to run after it.
        Knock
    }

    public enum Touch
    {
        None,
        Control,
        Instep,
        Laces,
        Header,
        Chest,
        Tackle,
        Block,
        Save
    }

    // The physical technique of a timed strike. Every kind has a wind-up, a contact tick and a follow-through.
    public enum Kick
    {
        None,
        Pass,
        Through,
        Loft,
        Cross,
        Shot,
        Volley,
        Header,
        Throw,
        Punt
    }

    public enum Phase
    {
        KickOff,
        Play,
        Throw,
        Corner,
        GoalKick,
        FreeKick,
        Goal,
        // Whistle blown for a foul: the free kick or penalty follows.
        Stopped,
        Interval,
        Shootout,
        Penalty,
        Finished
    }

    public enum Shape
    {
        FourThreeThree,
        FourFourTwo,
        ThreeFiveTwo,
        FourTwoThreeOne,
        FiveThreeTwo,
        ThreeFourThree
    }

    // Passing assistance: Assisted picks the receiver from the stick, Semi only snaps to a team-mate close to
    // the stick line, Manual sends the ball exactly where the stick points with the distance set by the hold.
    public enum Assist : byte
    {
        Assisted,
        Semi,
        Manual
    }

    public struct Command
    {
        public V Move;
        public Act Action;
        // Jockey doubles as the "close control" modifier in possession and as give-and-go on a pass.
        public bool Sprint, Jockey;
        public float Power;
        public Assist Assist;
        public Style Style;
        public Trick Trick;
        // Right stick: side of a skill move, or the direction in which to look for the next player to control.
        public V Look;
        // Held in defence: contain the carrier, send a second man to press, call the keeper out, and hold on to the carrier's
        // shirt. Press held by whom a pass is meant for lets it run through his legs.
        public bool Contain, Press, Rush, Pull;
        // A pass and move: the passer runs on for the return ball.
        public bool GiveGo;
        // Orders to the whole side (see Coaching.cs).
        public Call Call;
        // Cut a stoppage short. It ends once everyone at the controls has asked for it.
        public bool Skip;
    }

    public static class MathGame
    {
        public const float Dt = 1f / 120, Jog = 5.4f, R = .11f, End = 52.5f, Side = 34, Post = 3.66f, Bar = 2.44f;
        // FIFA posts and bar are 12 cm tubes; centres sit one radius outside the 7.32 x 2.44 m mouth.
        public const float Tube = .06f, Gravity = 9.81f, Drag = .0165f, RollDecel = 1.28f;
        // What the legs can do, in m/s². Professionals push off with 7.4 to 7.8 N per kilogram and brake harder than that. The same
        // studs hold him in a bend. The last step or two into a strike or a challenge stretches further than that.
        public const float PushOff = 7.6f, Studs = 9, Stretch = 13;
        public static float Len(V v) => Sqrt(v.X * v.X + v.Y * v.Y);
        public static float Dist(V a, V b) => Len(a - b);
        public static V Unit(V v) => v.LengthSquared() < .00001f ? default : v / Len(v);
        public static V Limit(V v, float m) => v.LengthSquared() > m * m ? Unit(v) * m : v;
        public static V Rotate(V v, float a)
        {
            SinCos(a, out float s, out float c);
            return new V(v.X * c - v.Y * s, v.Y * c + v.X * s);
        }
        public static V Left(V face) => new V(-face.Y, face.X);
        public static float Cross2(V a, V b) => a.X * b.Y - a.Y * b.X;
        // System.Numerics' own Lerp and Reflect use FMA where the CPU has it, which changes the last bit and
        // makes seeded matches drift between machines. Use these in the simulation instead.
        public static V Lerp(V a, V b, float t) => a * (1 - t) + b * t;
        public static V Reflect(V v, V n) => v - 2 * V.Dot(v, n) * n;
        // Closed form for dv/dt = -a - k v². Clamp at rest.
        public static float Launch(float d, float residual) => Sqrt((residual * residual + RollDecel / Drag) * Exp(2 * Drag * d) - RollDecel / Drag);
        // Forward speed of a lofted pass over a distance: it leaves the boot at about 32 degrees and hangs over the opponents
        // in between. Whipped crosses and driven balls fly flatter.
        public static float Loft(float d) => Max(10, Sqrt(d * 7.8f));
        public static float Whip(float d) => Max(11, Sqrt(d * 12));
        public static float Roll(float s, float t)
        {
            float u = Atan(s * Sqrt(Drag / RollDecel));
            return Log(Cos(Max(0, u - t * Sqrt(RollDecel * Drag))) / Cos(u)) / Drag;
        }
        // Time for a rolling ball launched at s to cover d (infinity when it stops short).
        public static float RollTime(float s, float d)
        {
            float u = Atan(s * Sqrt(Drag / RollDecel));
            float c = Cos(u) * Exp(Drag * d);
            if (c >= 1) return float.PositiveInfinity;
            return (u - Acos(c)) / Sqrt(RollDecel * Drag);
        }

        // Step length of a running footballer (metres per footfall). Cadence = speed / step.
        // The presentation authors its locomotion clips with exactly this relation so stance feet do not skate.
        public static float StepLength(float speed) => Math.Clamp(.55f + .19f * speed, .6f, 2.1f);

        // Body-frame contact geometry shared by the simulation and the animation clips.
        // At the strike the ball centre sits KickReach ahead of the pelvis and KickSide toward the kicking foot.
        public const float KickReach = .34f, KickSide = .11f, PlantSide = .19f;
        public static V ContactPoint(V p, V face, int foot, Kick kind)
        {
            float reach = kind switch { Kick.Header => .16f, Kick.Volley => .52f, Kick.Throw => .3f, Kick.Punt => .45f, _ => KickReach };
            float side = kind is Kick.Header or Kick.Throw ? 0 : kind == Kick.Volley ? .2f : KickSide;
            return p + face * reach + Left(face) * (foot == 0 ? side : -side);
        }

        // Wind-up length in ticks (120 Hz) from the start of the backswing to boot-ball contact.
        public static int WindUp(Kick kind, float power, Style style) =>
            WindUp(kind, power) + (style == Style.Power && kind == Kick.Shot ? 30 : 0);

        public static int WindUp(Kick kind, float power) => kind switch
        {
            Kick.Pass => 19 + (int)(5 * power),
            Kick.Through => 21 + (int)(4 * power),
            Kick.Loft => 26,
            Kick.Cross => 28,
            Kick.Shot => 25 + (int)(7 * power),
            Kick.Volley => 18,
            Kick.Header => 14,
            Kick.Throw => 36,
            Kick.Punt => 44,
            _ => 20
        };

        // Follow-through ticks after contact during which the kicker cannot play the ball again.
        public static int FollowThrough(Kick kind) => kind switch
        {
            Kick.Pass or Kick.Through => 30,
            Kick.Shot or Kick.Volley => 46,
            Kick.Header => 40,
            Kick.Throw => 30,
            Kick.Punt => 50,
            _ => 38
        };
    }

    // The ball in flight, bouncing and rolling. A size 5 ball: 0.43 kg, 11 cm radius, in air of 1.2 kg/m³, so a force
    // coefficient C gives C · Air · v² of acceleration.
    public struct Ball
    {
        const float Air = .053f;
        public V P, Velocity;
        public float H, Lift;
        // Rotation in rad/s: about the vertical (positive bends the path to its left) and topspin (negative is backspin).
        public float Spin, Top;

        // The drag crisis: the airflow round a football turns turbulent as it gets faster and drag drops to little more than a third.
        // Wind tunnels put the end of the drop at a Reynolds number of 2.2-3.0 · 10^5, 15 to 21 m/s.
        static float DragCoefficient(float v)
        {
            float x = Math.Clamp((v - 10) / 8, 0, 1);
            return .45f - .28f * x * x * (3 - 2 * x);
        }

        // One tick of free flight, without the ground. The lift coefficient of a spinning ball equals the spin parameter Rω/v
        // until it saturates, whatever the axis, and the lift costs drag: filmed free kicks have 0.23-0.29 of lift and 0.25-0.30 of drag.
        void Fly()
        {
            float s = Len(Velocity), v = Sqrt(s * s + Lift * Lift), spin = Sqrt(Spin * Spin + Top * Top);
            float lift = Min(R * spin, .33f * v), force = spin > .01f ? Air * lift / spin : 0;
            float drag = Air * (DragCoefficient(v) * v + .4f * lift), side = force * Spin, dip = force * Top;
            V along = s > .01f ? Velocity / s : default;
            Velocity += Dt * (new V(-Velocity.Y, Velocity.X) * side - drag * Velocity + along * (dip * Lift));
            Lift -= Dt * (Gravity + drag * Lift + dip * s);
            H += Lift * Dt;
            P += Velocity * Dt;
            Spin *= .998f;
            Top *= .998f;
        }

        // Friction acts on the slipping contact patch: it brakes the ball, or drives it on when topspin outruns it,
        // until the ball rolls. A thin shell keeps 3/5 of a pure slide.
        void Bounce()
        {
            float s = Len(Velocity), impact = -Lift, grip = .5f * 1.6f * impact;
            float change = Math.Clamp(.4f * (s - Top * R), -grip, grip);
            if (s > .01f) Velocity *= Max(0, s - change) / s;
            Top += 1.5f * change / R;
            Spin *= .7f;
            H = R;
            // Good turf returns 0.6 of the speed of a two-metre drop, and less of a harder landing.
            Lift = impact > .9f ? impact * Max(.45f, .68f - .012f * impact) : 0;
        }

        public void Step()
        {
            if (H <= R && Lift <= 0)
            {
                float s = Len(Velocity);
                float next = Max(0, s - (RollDecel + Drag * s * s) * Dt);
                P += Velocity * (Dt * .5f * (1 + next / Max(.00001f, s)));
                Velocity *= next / Max(.00001f, s);
                Top = next / R;
                Spin *= .98f;
            }
            else
            {
                Fly();
                if (H <= R) Bounce();
            }

            // Collide with the post and bar tubes, not the inner mouth edges.
            float hit = R + Tube, x = Abs(P.X) - End;
            float postY = Post + Tube, yPost = Abs(P.Y) - postY;
            float barH = Bar + Tube, zBar = H - barH;
            float dPost = x * x + yPost * yPost, dBar = x * x + zBar * zBar;
            bool hitPost = dPost < hit * hit && H < Bar + Tube + R;
            bool hitBar = dBar < hit * hit && Abs(P.Y) < postY + Tube;
            if (hitPost || hitBar)
            {
                bool bar = hitBar && (!hitPost || dBar < dPost);
                float d = bar ? dBar : dPost;
                var normal = new V(Sign(P.X) * x, bar ? 0 : Sign(P.Y) * yPost);
                float z = bar ? zBar : 0;
                float approach = V.Dot(normal, Velocity) + z * Lift;
                if (approach < 0)
                {
                    float impulse = 1.7f * approach / Max(.00001f, d);
                    Velocity -= normal * impulse;
                    if (bar)
                        Lift -= z * impulse;
                }
            }
        }

        // Launch at a horizontal speed so that the flight, with the spin already set, passes through a point. Returns the
        // flight time. Each round flies the ball and corrects the direction and the lift by what it missed. Aimed straight, it
        // sets off towards the point and the spin carries it away from there.
        public float Launch(V target, float height, float speed, bool straight = false)
        {
            V to = target - P;
            float d = Max(.5f, Len(to)), time = d / (speed * .92f), turn = 0;
            float lift = (height - H + .5f * Gravity * time * time) / time;
            V axis = to / d;
            for (int round = 0; round < 4; round++)
            {
                var b = this;
                b.Velocity = Rotate(axis, turn) * speed;
                b.Lift = lift;
                int ticks = 0;
                float along = 0, before = 0;
                while (along < d && ticks < 480)
                {
                    before = along;
                    b.Fly();
                    ticks++;
                    along = V.Dot(b.P - P, axis);
                }
                time = Max(.05f, (ticks - Math.Clamp((along - d) / Max(.001f, along - before), 0, 1)) * Dt);
                if (!straight) turn -= Cross2(axis, b.P - P) / Max(d, along);
                lift += (height - b.H) / time;
            }
            Velocity = Rotate(axis, turn) * speed;
            Lift = lift;
            return time;
        }

        // Inside the goal frame, wherever the ball is along the pitch.
        public bool InMouth => Abs(P.Y) < Post - R && H < Bar - R;

        // Ballistic prediction without mutating the ball.
        public Ball After(int ticks)
        {
            var b = this;
            for (int i = 0; i < ticks; i++) b.Step();
            return b;
        }
    }

    public sealed class Player
    {
        public Player Copy() => (Player)MemberwiseClone();
        public int Id, Cooldown, LastAction, Decision;
        // Tick of the latest tackle attempt, whether or not it reached the ball (read by presentation).
        public int TackleTick = -1000, DiveTick = -1000;
        // The latest jump in a wall (see Match.Rise).
        public int LeapTick = -1000;
        // Ticks left in a slide tackle or keeper dive (steering locked while > 0).
        public int Slide, Down, Bookings, Offences, FallTick = -999;
        public bool SentOff => Bookings >= 2;
        public int Team => Id / 11;
        // His place in the formation, as in Positions.Of. He begins in that of his number in the match and may be sent to another one.
        public int Spot;
        // Whether he has to be in his place as soon as he can.
        public bool Haste;
        // What is left of him for the rest of the match, from 1 at kick-off, and what a metre takes of it. His breath never comes back beyond it.
        public float Fresh = 1, Wear;
        public bool Keeper => Id % 11 == 0;

        public V P, Velocity, Face, Lean, Target;
        // The target as last planned, how far that plan moved it, and how far it moves in a tick until the next one.
        public V Planned, Shift, Drift;
        // Who he is, the place he plays and his role there. Strange is how little he knows that place, from 0 at home to .75.
        public Profile Who { get; private set; } = null!;
        public Position Place { get; private set; }
        public Role Role { get; private set; }
        public float Strange { get; private set; }
        // How far a stat is above 75, in the steps of Profile.
        public float Is(Stat stat) => Who.Scale(stat);
        // The same as a share of a perfect execution.
        public float Rate(Stat stat) => Rate(Who.Scale(stat));
        public static float Rate(float steps) => .885f + .09f * steps;
        public bool Has(Talent talent) => Who.Has(talent);

        // What his stats make of his body: top speed (m/s), push-off and grip in a bend (m/s²).
        public float Pace, Drive, Grip;
        // Balance is what he has of it at this moment. Brace is 1 while leaning on an opponent and fades, BraceSide is where he is (+1 left).
        public float Balance = 1, Brace, BraceSide;
        public Touch Contact;
        public bool Rushing;
        // A CPU carrier keeping the ball until something better turns up.
        public bool Holds;
        public float Stride, Shield, Stamina = 1;
        // Preferred foot: 0 left, 1 right. WeakFoot scales accuracy with the other foot (0..1).
        public int Foot => Who.Foot;
        public float WeakFoot => .2f * Who.Weak;

        public void Be(Profile who, Position place, Role role)
        {
            (Who, Place, Role, Strange) = (who, place, role, 1 - who.Fit(place));
            Pace = 7.7f + .57f * Is(Stat.SprintSpeed);
            Drive = MathGame.PushOff * (1 + .115f * Is(Stat.Acceleration)) * (Has(Talent.Starter) ? 1.06f : 1);
            Grip = MathGame.Studs * (1 + .15f * Is(Stat.Agility));
        }

        // Timed strike. KickStrike is the tick of boot (or head or hand) contact with the ball.
        public Kick KickKind;
        public int KickStart = -1000, KickStrike = -1000, KickFoot = 1, KickTarget = -1, KickResult;
        public V KickAim;
        public float KickPower;
        public bool KickHuman, KickGiveGo;
        public Assist KickAssist;
        public Act KickAct;
        public Style KickStyle;
        // Skill move: its start, the way in, the way out and the speed carried into it.
        public Trick Trick;
        public int TrickTick = -1000;
        public V TrickFrom, TrickExit;
        public float TrickSpeed;
        // Sent the wrong way by a skill move until this tick.
        public int FooledUntil = -1;
        public V FooledMove;
        // Low, sideways-on defending stance (read by presentation).
        public bool Jockeying;
        // Dribble touches: tick and foot of the latest touch, and its kind (0 close, 1 running, 2 knock-on, 3 first touch).
        public int TouchTick = -1000, TouchFoot, TouchKind;
        // Goalkeeper hand contact: tick, ball centre at contact (x, y, height), catch or parry, hands used (1 L, 2 R, 3 both).
        public int SaveTick = -1000, SaveHands;
        public float SaveX, SaveY, SaveH;
        public bool SaveCatch, Holding;
        // Tick at which a keeper took the ball into his hands (see Match.HoldLimit).
        public int HoldTick = -1000;
        // Standing tackle lunge and its foot.
        public int LungeTick = -1000, LungeFoot = 1;
        // A collision stagger (presentation) and the tick a run was requested until.
        public int StumbleTick = -1000;
        public V StumbleDir;
        // A run off the ball, in one or two parts: until RunTurn he goes to RunTarget, then to RunNext. Before the ball is played he
        // goes no further than Early metres beyond the last defender but one.
        public int RunUntil = -1, RunTurn = -1;
        public V RunTarget, RunNext;
        public float Early;

        public void Dart(V target, int until, float early = -.3f)
        {
            RunTarget = RunNext = target;
            (RunUntil, RunTurn, Early) = (until, -1, early);
        }

        // A long touch he has been asked for: until when, and which way.
        public int PushUntil = -1;
        public V PushWay;
        // Ticks he has been holding on to an opponent.
        public int Clutch;
        // Direction of the strike chosen at wind-up (the body turns toward it).
        public V KickDir;
        // How far his body deceives whoever tries to read the direction of a shot or cross from it: -1 to 1, mostly little.
        public float KickFeint;
        // A pressed action waiting for the ball (one-touch passes, volleys, headers).
        public Command Intent;
        public int IntentUntil = -1;
        // CPU plan for the next strike: receiver, destination and technique.
        public int PlanTarget = -1;
        public V PlanDest;
        public Act PlanAct;
        public float PlanPower;
        // Goalkeeper dive: its direction (none for a jump on the spot) and the height the hands go to.
        public V DiveDir;
        public float DiveH;
        public int DiveFor = -1000;
        // The backswing begins at most one full wind-up before contact; before that a first-time striker is still
        // running onto the ball (the presentation plays approach strides, then the swing).
        public int SwingStart => Math.Max(KickStart, KickStrike - MathGame.WindUp(KickKind, KickPower, KickStyle));
        // On the ground after a fall, until he has climbed back to his feet.
        public bool Grounded(int tick) => tick - FallTick < 165;
        public bool Tricking(int tick) => Trick != Trick.None && tick - TrickTick < Match.TrickTicks(Trick);
        public bool Kicking(int tick) => KickKind != Kick.None && tick <= KickStrike;

        public void Move(Command input, V ball, bool carrying = false)
        {
            // With both triggers he keeps facing the ball, or the man in front of him, at a run.
            float top = input.Jockey ? input.Sprint ? 5 : 3.6f : input.Sprint ? Top : Jog;
            if (carrying) top *= input.Jockey ? .8f : input.Sprint ? .92f : .9f;
            V desired = Limit(input.Move, 1) * top;
            // Getting up after a slide or dive: slow, heavy first steps.
            if (Down > 0) { Down--; desired *= .3f; }
            // Who only adjusts his position keeps his body open to the ball; who runs turns to where he runs.
            float run = carrying ? 1 : input.Jockey ? 0 : Math.Clamp((Len(desired) - 1.6f) / 1.6f, 0, 1);
            V turn = Unit(desired) * run + Unit(ball - P) * (1 - run);
            float angle = turn.LengthSquared() < .01f ? 0 : Atan2(Face.X * turn.Y - Face.Y * turn.X, V.Dot(Face, turn));
            bool pivot = carrying && !input.Sprint;
            float nimble = 1 + .18f * Is(Stat.Agility), rate = Dt * nimble * (pivot ? 14f : Max(4.2f, 12 - .9f * Len(Velocity)));
            Face = Unit(Rotate(Face, Math.Clamp(angle * 18 * nimble * Dt, -rate, rate)));
            // Running speed is tied to where the body faces: a player cannot sprint sideways or backwards.
            if (!input.Jockey && V.Dot(desired, Face) < .7f * Len(desired)) desired = Limit(desired, 4.2f);
            V acc = Push((desired - Velocity) * 12);
            Lean += (acc * .016f - Lean) * Dt * 10;
            Balance += Dt * 4 * (1 - .22f * Abs(Sin(angle)) * Len(Velocity) / 8 - Balance);
            Velocity += acc * Dt;
            float speed = Len(Velocity);
            Advance(Dt);
            float spent = .022f * (1 - .28f * Is(Stat.Stamina)) * (Has(Talent.Engine) ? .75f : 1);
            Fresh = Max(.4f, Fresh - Wear * speed * Dt * (speed > 6 ? 2 : 1));
            Stamina = Math.Clamp(Stamina + Dt * (speed > 6 ? -spent : speed < 3 ? .014f : .002f), 0, Fresh);
            if (!carrying) Shield = 0;
            Travel();
            Cooldown--;
            Brace = Max(0, Brace - 3 * Dt);
        }

        // Fatigue trims the sprint gradually: a spent player is slower, never unusable.
        public float Top => Pace * (.88f + .12f * Stamina);

        // The speed at which his legs have no force left to push with.
        float Ceiling => 1.03f * Top;

        // How far he runs flat out in a time, from a speed: the exact solution of that push.
        public float Reach(float speed, float time)
        {
            float gone = Ceiling / Drive;
            return Ceiling * time - (Ceiling - speed) * gone * (1 - Exp(-time / gone));
        }

        // How long he needs for a distance from a speed. Running the other way he has to stop first.
        public float RunTime(float speed, float distance)
        {
            float stop = Max(0, -speed) / Studs;
            distance += .5f * Studs * stop * stop;
            speed = Math.Clamp(speed, 0, .97f * Ceiling);
            // A close guess and one round of Newton's method, which leaves an error of a millisecond.
            float top = Ceiling, gone = top / Drive, lack = 1 - speed / top;
            float ease = 2 * distance / (speed + Sqrt(speed * speed + 2 * Drive * lack * distance) + .0001f) / gone;
            float time = distance / top + lack * gone * (1 - 1 / (1 + ease + .8f * ease * ease));
            float left = lack * top * Exp(-time / gone);
            time += (distance - top * time + (lack * top - left) * gone) / Max(1, top - left);
            return stop + time;
        }

        // What he gets of an acceleration he asks for. The push forward fades in a straight line as he gets faster. Braking and
        // turning share what the studs hold.
        V Push(V ask)
        {
            float speed = Len(Velocity), firm = Balance * (.9f + .1f * Stamina), hold = Grip * firm;
            V way = speed > .5f ? Velocity / speed : Unit(ask);
            float along = V.Dot(ask, way), across = Cross2(way, ask);
            float most = along > 0 ? Drive * firm * Max(0, 1 - speed / Ceiling) : hold;
            along = Math.Clamp(along, -most, most);
            float side = Sqrt(Max(0, hold * hold - along * along));
            return way * along + Left(way) * Math.Clamp(across, -side, side);
        }

        // Cover the ground of one tick without leaving the pitch surround.
        public void Travel()
        {
            P += Velocity * Dt;
            P.X = Math.Clamp(P.X, -End - 2.5f, End + 2.5f);
            P.Y = Math.Clamp(P.Y, -Side - 2.5f, Side + 2.5f);
        }

        // Advance the gait phase from ground speed so footfalls match the distance covered (two steps per cycle).
        public void Advance(float dt)
        {
            float speed = Len(Velocity);
            if (speed < .25f)
            {
                // Settle into the nearest double-support phase while standing.
                float target = Stride < PI * .5f || Stride > PI * 1.5f ? (Stride > PI ? 2 * PI : 0) : PI;
                Stride += Math.Clamp(target - Stride, -dt * 3, dt * 3);
                Stride = (Stride + 2 * PI) % (2 * PI);
                return;
            }
            Stride = (Stride + dt * PI * speed / StepLength(speed)) % (2 * PI);
        }

        // Gait phase of one foot in [0, 1): 0 is its footfall, 0..~.4 stance, then swing.
        public float FootPhase(int foot) => ((Stride / (2 * PI) + (foot == 0 ? 0 : .5f)) % 1 + 1) % 1;
    }
}
