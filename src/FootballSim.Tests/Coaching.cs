using Xunit.Abstractions;
using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Mentality, plans and orders, and what a side does differently because of them.
public class Coaching(ITestOutputHelper log)
{
    private static Command Say(Call call) => new() { Call = call };

    // The average place of a group of home players over ten seconds in which nobody plays the ball, after an order.
    private static float Place(Call call, int times, V ball, bool ours, Func<Player, bool> who)
    {
        var m = Carrier(4, V.Zero);
        for (int i = 0; i < times; i++) m.Step(Say(call), new Command());
        float sum = 0;
        int n = 0;
        for (int t = 0; t < 1200; t++)
        {
            m.Ball = new Ball { P = ball, H = MathGame.R };
            var holder = m.Players[ours ? 9 : 20];
            (holder.P, holder.Velocity) = (ball - new V(.4f, 0), default);
            if (m.Carrier != holder.Id) m.GiveBall(holder.Id);
            m.Step(new Command(), new Command());
            if (t < 600) continue;
            foreach (var p in m.Players)
                if (p.Team == 0 && p.Id != 9 && !p.Keeper && who(p)) { sum += p.P.X; n++; }
        }
        return sum / n;
    }

    [Fact]
    public void MentalityMovesTheWholeSide()
    {
        float calm = Place(Call.Calmer, 2, new V(5, 0), true, _ => true), even = Place(Call.None, 1, new V(5, 0), true, _ => true),
            bold = Place(Call.Bolder, 2, new V(5, 0), true, _ => true);
        log.WriteLine($"mean depth with the ball: {calm:F1}, {even:F1}, {bold:F1}");
        Assert.True(calm < even - 1 && even < bold - 1);
        calm = Place(Call.Calmer, 2, new V(5, 0), false, _ => true);
        bold = Place(Call.Bolder, 2, new V(5, 0), false, _ => true);
        log.WriteLine($"mean depth without it: {calm:F1}, {bold:F1}");
        Assert.True(calm < bold - 2);
    }

    [Fact]
    public void MentalityHasFiveSteps()
    {
        var m = UnderWay();
        for (int i = 0; i < 5; i++) m.Step(Say(Call.Bolder));
        Assert.Equal(Match.Boldest, m.Mentality(0));
        for (int i = 0; i < 9; i++) m.Step(Say(Call.Calmer));
        Assert.Equal(-Match.Boldest, m.Mentality(0));
    }

    [Fact]
    public void APlanStaysUntilItIsCalledAgainAndOrdersComeOnTop()
    {
        var m = UnderWay();
        m.Step(Say(Call.Possession));
        Assert.Equal(Call.Possession, m.Strategy(0));
        m.Step(Say(Call.LongBall));
        Assert.Equal(Call.LongBall, m.Strategy(0));
        m.Step(Say(Call.Swap));
        Assert.True(m.InForce(0, Call.Swap) && m.InForce(0, Call.LongBall));
        m.Step(Say(Call.LongBall));
        m.Step(Say(Call.Swap));
        Assert.False(m.InForce(0, Call.Swap) || m.InForce(0, Call.LongBall));
        m.Step(Say(Call.Trap));
        Assert.True(m.InForce(0, Call.Trap));
        for (int i = 0; i < 300; i++) m.Step(new Command());
        Assert.False(m.InForce(0, Call.Trap));
    }

    [Fact]
    public void TheOffsideTrapStepsUpTogether()
    {
        var m = Carrier(4, new V(0, 0));
        void Hold() { m.Ball = new Ball { P = new V(5, 0), H = MathGame.R }; (m.Players[20].P, m.Players[20].Velocity) = (new V(5.4f, 0), default); if (m.Carrier != 20) m.GiveBall(20); }
        for (int t = 0; t < 700; t++) { Hold(); m.Step(new Command(), new Command()); }
        // Number 4 is out pressing the ball.
        float before = Enumerable.Range(1, 3).Average(i => m.Players[i].P.X);
        m.Step(Say(Call.Trap), new Command());
        // The line may be running back when the call comes, and turning round takes most of a second.
        for (int t = 0; t < 235; t++) { Hold(); m.Step(new Command(), new Command()); }
        float[] line = Enumerable.Range(1, 3).Select(i => m.Players[i].P.X).ToArray();
        log.WriteLine($"back line from {before:F1} to {line.Average():F1}, {line.Max() - line.Min():F1} m deep");
        Assert.True(line.Average() > before + 4);
        Assert.True(line.Max() - line.Min() < 6);
    }

    [Fact]
    public void SwappedWingersChangeSides()
    {
        float Wing(Call call) => PlaceY(call);
        Assert.True(Wing(Call.None) * Wing(Call.Swap) < 0);

        static float PlaceY(Call call)
        {
            var m = Carrier(4, V.Zero);
            m.Step(Say(call), new Command());
            for (int t = 0; t < 1500; t++)
            {
                m.Ball = new Ball { P = new V(-5, 0), H = MathGame.R };
                (m.Players[9].P, m.Players[9].Velocity) = (new V(-5.4f, 0), default);
                if (m.Carrier != 9) m.GiveBall(9);
                m.Step(new Command(), new Command());
            }
            return m.Players[8].P.Y;
        }
    }

    [Fact]
    public void ACpuSideChasesAGameAndProtectsALead()
    {
        var m = new Match(9, halfSeconds: 60, knockout: false);
        m.Teams[0].Goals = 1;
        while (m.State != Phase.Finished && m.Minute < 87) m.Step();
        // Whatever else has happened, both sides know the score.
        int lead = Math.Sign(m.Teams[0].Goals - m.Teams[1].Goals);
        log.WriteLine($"{m.Teams[0].Goals} - {m.Teams[1].Goals}, mentality {m.Mentality(0)} and {m.Mentality(1)}, plans {m.Strategy(0)} and {m.Strategy(1)}");
        Assert.Equal(-2 * lead, m.Mentality(0));
        Assert.Equal(2 * lead, m.Mentality(1));
    }

    [Fact]
    public void ASideAtTheControlsIsNotCoachedByTheComputer()
    {
        var m = new Match(9, halfSeconds: 60, knockout: false);
        m.Teams[1].Goals = 3;
        while (m.State != Phase.Finished) { m.Step(new Command()); Assert.Equal((0, Call.None), (m.Mentality(0), m.Strategy(0))); }
    }
}
