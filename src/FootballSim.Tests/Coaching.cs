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
        // Until the line has settled: it runs back with every man who goes into space.
        for (int t = 0; t < 1000; t++) { Hold(); m.Step(new Command(), new Command()); }
        // Number 4 is out pressing the ball.
        float before = Enumerable.Range(1, 3).Average(i => m.Players[i].P.X);
        m.Step(Say(Call.Trap), new Command());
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

    // A match of a real club against the computer, well under way, in open play.
    private static Match Real(int club = 0)
    {
        var m = new Match(11, Lineup.Of(club), Lineup.Of(1), 180, false);
        while (m.State != Phase.Play || m.Tick < 900) m.Step(new Command());
        return m;
    }

    private static int[] Numbers(Match m) => [.. Enumerable.Range(0, 11).Select(i => (int)m.Players[i].Who.Number)];

    [Fact]
    public void AnotherFormationMovesTheSameElevenMen()
    {
        var m = Real();
        var before = Numbers(m);
        foreach (var shape in Enum.GetValues<Shape>())
        {
            m.Step(Match.Reform(shape));
            Assert.Equal(shape, m.Formation(0));
            Assert.Equal(before, Numbers(m));
            Assert.Equal(Enumerable.Range(0, 11), Enumerable.Range(0, 11).Select(i => m.Players[i].Spot).Order());
            Assert.All(Enumerable.Range(0, 11), i => Assert.Equal(Positions.Of(shape)[m.Players[i].Spot].Position, m.Players[i].Place));
            Assert.Equal(0, m.Players[0].Spot);
        }
    }

    [Fact]
    public void TwoMenTradePlacesButNobodyTradesWithTheKeeper()
    {
        var m = Real();
        var (one, other) = (m.InPlace(0, 2), m.InPlace(0, 10));
        m.Step(Match.Trade(one, other));
        Assert.Equal((10, 2), (one.Spot, other.Spot));
        m.Step(Match.Trade(m.Players[0], m.InPlace(0, 10)));
        Assert.Equal(0, m.Players[0].Spot);
    }

    [Fact]
    public void ARoleCanBeGivenDuringAMatch()
    {
        var m = Real();
        var man = m.InPlace(0, 2);
        var roles = Roles.Of(Positions.Line(man.Place)).ToArray();
        for (int i = 0; i < roles.Length; i++)
        {
            m.Step(Match.Assign(man, i));
            Assert.Equal((roles[i], 2), (man.Role, man.Spot));
        }
        m.Step(Match.Assign(man, 9));
        Assert.Equal(roles[^1], man.Role);
    }

    [Fact]
    public void ASubstituteComesOnAtTheNextStoppageAndNobodyComesBack()
    {
        var m = Real();
        List<Incident> told = [];
        m.Happened += told.Add;
        var man = m.InPlace(0, 9);
        int off = man.Who.Number, on = m.Lineup(0).Bench[6].Number;
        man.Bookings = 1;
        m.Step(Match.Bring(6, man));
        Assert.Equal((1, 0, off), (m.Waiting(0).Length, m.ChangesMade(0), (int)man.Who.Number));
        for (int i = 0; m.ChangesMade(0) == 0 && i < 120 * 400; i++) m.Step(new Command());
        man = m.Players[man.Id];
        Assert.Equal((on, 1f, 0, 9), ((int)man.Who.Number, man.Fresh, man.Bookings, man.Spot));
        Assert.Contains(told, e => e.Kind == Moment.Change && e.Player == man.Id);
        // The bench now holds him who went off only by name: he may not return, nor may the same man come on twice.
        Assert.False(m.Available(0, 6));
        m.Step(Match.Bring(6, m.InPlace(0, 8)));
        Assert.Equal(0, m.Waiting(0).Length);
    }

    [Fact]
    public void FiveChangesAreAllowedAndAKeeperOnlyForAKeeper()
    {
        var m = Real();
        // The reserve goalkeeper does not play in the field.
        m.Step(Match.Bring(0, m.InPlace(0, 5)));
        Assert.Equal(0, m.Waiting(0).Length);
        for (int i = 1; i <= 6; i++) m.Step(Match.Bring(i, m.InPlace(0, i)));
        Assert.Equal(Match.MostChanges, m.Waiting(0).Length);
        // Asked for again, a change is called off.
        m.Step(Match.Bring(1, m.InPlace(0, 1)));
        Assert.Equal(Match.MostChanges - 1, m.Waiting(0).Length);
    }

    [Fact]
    public void MenTireAndTheComputerBringsOnFreshOnes()
    {
        double fresh = 0, changes = 0;
        const int games = 16;
        for (uint g = 1; g <= games; g++)
        {
            var m = new Match(g * 7919, Lineup.Of((int)g % 4), Lineup.Of((int)(g + 1) % 4), 180, false);
            while (m.Minute < 57 && m.State != Phase.Finished) m.Step();
            fresh += m.Players.Where(p => !p.Keeper).Average(p => p.Fresh) / games;
            while (m.State != Phase.Finished) m.Step();
            Assert.All(new[] { 0, 1 }, t => Assert.InRange(m.ChangesMade(t), 0, Match.MostChanges));
            changes += (m.ChangesMade(0) + m.ChangesMade(1)) / 2.0 / games;
        }
        log.WriteLine($"left after an hour {fresh:F2}, changes a side {changes:F1}");
        Assert.InRange(fresh, .6, .9);
        Assert.InRange(changes, 2.5, 5);
    }
}
