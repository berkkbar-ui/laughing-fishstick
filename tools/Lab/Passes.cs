using FootballSim;
using V = System.Numerics.Vector2;

// Passes as somebody with a stick plays them. Moments from matches of the computer are played on by a hand that means one team-mate and points roughly
// at him, and it is counted who gets the ball. On a keyboard it can only point in eight directions and takes the nearest one, on a gamepad it is off by a
// normal distribution. It holds the button about as long as the distance asks for.
internal static class Passes
{
    // open: nobody within five metres of him, or a clear run ahead of him for a through ball, and on the ground nobody in between either. marked: an opponent
    // within a metre and a half of him. blocked: an opponent stands on the line of a ball on the ground.
    // wide: the stick points where there is nobody within 30 degrees, and the man who is meant is the next one to it.
    private static readonly string[] Cases = ["open", "marked", "blocked", "wide"];
    private static readonly (Act Act, Style Style, string Name)[] Kinds = [(Act.Pass, Style.Normal, "pass"), (Act.Through, Style.Normal, "through"), (Act.Through, Style.Chip, "chipped"), (Act.Loft, Style.Normal, "loft")];
    internal enum End { Him, Mate, Opponent, Out, Offside, Nobody }
    // speed: that of the ball as he takes it, in metres a second. kept: whether his side still has it a second later, with nobody touching the stick. away: how far from him the ball is a third of a second after his first touch.
    internal readonly record struct Result(string Case, string Kind, End End, bool Chosen, float Speed = 0, bool Kept = false, float Away = 0);

    public static void Run(int matches, float degrees)
    {
        var results = Measure(matches, degrees);
        Console.WriteLine($"{matches} matches, {(degrees == 0 ? "the eight directions of a keyboard" : $"a stick that is off by {degrees} degrees as a standard deviation")}");
        foreach (string what in Cases)
            foreach (var kind in Kinds)
            {
                var all = results.Where(r => r.Case == what && r.Kind == kind.Name).ToArray();
                if (all.Length == 0) continue;
                var his = all.Where(r => r.End == End.Him).ToArray();
                Console.WriteLine($"{what,-8}{kind.Name,-8}{all.Length,5} passes  " + string.Join("  ", Enum.GetValues<End>().Select(e => $"{e.ToString().ToLower()} {Share(all, r => r.End == e):0.0} %"))
                    + $"  chosen {Share(all, r => r.Chosen):0.0} %, then his {Share(all.Where(r => r.Chosen), r => r.End == End.Him):0.0} %  at {(his.Length > 0 ? his.Average(r => r.Speed) : 0):0.0} m/s, fast ones {Share(his, r => r.Speed > 12):0.0} %, {(his.Length > 0 ? his.Average(r => r.Away) : 0):0.00} m off him, kept {Share(his, r => r.Kept):0.0} %");
            }
    }

    public static Result[] Measure(int matches, float degrees) => [.. Enumerable.Range(0, matches).AsParallel().SelectMany(i => Moments((uint)(i * 97 + 5), degrees))];

    // The part of them, in percent, of which something is true.
    public static double Share(IEnumerable<Result> some, Func<Result, bool> what) => 100.0 * some.Count(what) / Math.Max(1, some.Count());

    private static List<Result> Moments(uint seed, float degrees)
    {
        var found = new List<Result>();
        var chance = new Random((int)seed);
        var m = new Match(seed, Lineup.Of((int)(seed % 4)), Lineup.Of((int)(seed / 4 % 4)), 240, false);
        int held = 0;
        while (m.State != Phase.Finished)
        {
            m.Step();
            held = m.State == Phase.Play && m.Carrier >= 0 && !m.Players[m.Carrier].Keeper && !m.Players[m.Carrier].Kicking(m.Tick) ? held + 1 : 0;
            if (held < 24 || m.Tick % 40 != 0) continue;
            foreach (string what in Cases)
                foreach (var kind in Kinds)
                {
                    var men = Enumerable.Range(m.Carrier / 11 * 11 + 1, 10).Where(q => Fits(m, m.Players[q], what, kind.Act, kind.Style == Style.Chip)).ToArray();
                    double off = degrees * Math.Sqrt(-2 * Math.Log(1 - chance.NextDouble())) * Math.Cos(2 * Math.PI * chance.NextDouble());
                    double hold = .3 * (chance.NextDouble() - .5);
                    double anywhere = 2 * Math.PI * chance.NextDouble();
                    if (men.Length == 0) continue;
                    var him = m.Players[men[chance.Next(men.Length)]];
                    if (what == "wide")
                    {
                        double Off(Player q) => Math.Abs(Math.IEEERemainder(Math.Atan2(q.P.Y - m.Ball.P.Y, q.P.X - m.Ball.P.X) - anywhere, 2 * Math.PI)) * 180 / Math.PI;
                        var mates = m.Players.Where(q => q.Team == him.Team && q.Id != m.Carrier && !q.SentOff && V.Distance(q.P, m.Ball.P) < 45);
                        him = mates.MinBy(Off)!;
                        if (Off(him) < 30) continue;
                        off = (anywhere - Math.Atan2(him.P.Y - m.Ball.P.Y, him.P.X - m.Ball.P.X)) * 180 / Math.PI;
                    }
                    found.Add(Play(m.Snapshot(), him.Id, what, kind, what == "wide" || degrees > 0 ? (float)off : null, (float)hold));
                }
        }
        return found;
    }

    private static bool Fits(Match m, Player q, string what, Act kind, bool chip)
    {
        int dir = m.Direction(q.Team);
        var ball = m.Ball.P;
        float far = V.Distance(q.P, ball);
        if (q.SentOff || q.Id == m.Carrier || q.P.X * dir > Math.Max(Line(m, q.Team), ball.X * dir) - .3f) return false;
        if (kind == Act.Pass ? far is < 6 or > 26 : kind == Act.Loft ? far is < 16 or > 42 : far is < 7 or > 32 || (q.P.X - ball.X) * dir < 2) return false;
        if (what == "wide") return true;
        float space = m.Space(q.Team, q.P);
        if (what == "marked") return space < 1.5f;
        // Ahead of him there is grass that he reaches well before anybody else.
        var spot = kind == Act.Through ? q.P + V.Normalize(q.Velocity + new V(dir * 3.5f, 0)) * 7 : q.P;
        float between = m.Players.Where(o => o.Team != q.Team && !o.SentOff).Min(o => Beside(o.P, ball, spot));
        if (what == "blocked") return kind != Act.Loft && !chip && between < .8f && space > 2;
        if (kind == Act.Loft) return space > 5;
        return (chip || between > 2.2f) && (kind == Act.Pass ? space > 4 : spot.X * dir < 48 && m.Space(q.Team, spot) > 7 && space > 2);
    }

    // How far a man is from the line between two points.
    private static float Beside(V man, V from, V to)
    {
        var way = to - from;
        return V.Distance(man, from + way * Math.Clamp(V.Dot(man - from, way) / way.LengthSquared(), 0, 1));
    }

    // How far up the last man but one of the other side stands.
    private static float Line(Match m, int team) => m.Players.Where(o => o.Team != team && !o.SentOff).Select(o => o.P.X * m.Direction(team)).OrderDescending().ElementAt(1);

    private static Result Play(Match m, int him, string what, (Act Act, Style Style, string Name) kind, float? aside, float hold)
    {
        int from = m.Carrier, team = from / 11;
        var to = m.Players[him].P - m.Ball.P;
        const float corner = MathF.PI / 4;
        float way = MathF.Atan2(to.Y, to.X), at = aside is float by ? way + by * MathF.PI / 180 : MathF.Round(way / corner) * corner;
        var stick = new V(MathF.Cos(at), MathF.Sin(at));
        float power = Math.Clamp((to.Length() - (kind.Act == Act.Loft ? 12 : 6)) / 30 + hold, .05f, 1);
        bool offside = false, chosen = false, away = false;
        m.Happened += e => offside |= e.Kind == Moment.Offside;
        for (int i = 0; i < 720; i++)
        {
            // Pressed once, and the stick stays where it is until the ball has been gone for a moment.
            var order = new Command { Action = i == 0 ? kind.Act : Act.None, Style = kind.Style, Power = i == 0 ? power : 0, Move = i < 70 ? stick : default };
            float speed = m.Ball.Velocity.Length();
            if (team == 0) m.Step(order);
            else m.Step(null, order);
            if (!away)
            {
                away = m.Carrier < 0 && m.Last == from;
                chosen = m.Receiver == him;
                if (!away && m.Carrier != from) return new(what, kind.Name, m.Carrier < 0 ? End.Nobody : End.Opponent, chosen);
                if (!away) continue;
            }
            if (offside) return new(what, kind.Name, End.Offside, chosen);
            if (m.State != Phase.Play) return new(what, kind.Name, End.Out, chosen);
            if (m.Carrier >= 0)
            {
                var end = m.Carrier == him ? End.Him : m.Carrier / 11 == team ? End.Mate : End.Opponent;
                float off = 0;
                for (int k = 0; k < 120 && m.State == Phase.Play; k++)
                {
                    if (team == 0) m.Step(new Command());
                    else m.Step(null, new Command());
                    if (k == 40) off = V.Distance(m.Ball.P, m.Players[him].P);
                }
                return new(what, kind.Name, end, chosen, speed, m.State == Phase.Play && m.Last / 11 == team, off);
            }
        }
        return new(what, kind.Name, End.Nobody, chosen);
    }
}
