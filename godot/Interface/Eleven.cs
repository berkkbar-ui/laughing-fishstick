using FootballSim;
using System;
using System.Linq;

// A team that can be changed on the page Team: before a match the line-up that will be sent out, during one the men who are on the pitch.
internal abstract class Eleven
{
    public abstract int Club { get; }
    public abstract Shape Shape { get; }
    public abstract Call Plan { get; }
    public abstract Profile Man(int place);
    public abstract Role Role(int place);
    public abstract Profile[] Bench { get; }
    // Whether somebody of the bench can still come on.
    public virtual bool Free(int bench) => true;

    public abstract void Reform(Shape shape);
    public abstract void Replan(Call plan);
    public abstract void Assign(int place, int role);
    public abstract void Trade(int place, int other);
    public abstract void Bring(int bench, int place);

    public Position Place(int place) => Positions.Of(Shape)[place].Position;
    public ReadOnlySpan<Role> Duties(int place) => Roles.Of(Positions.Line(Place(place)));
    public int Overall(int place) => Man(place).Overall(Place(place));
    public string Name(Profile man) => Squads.Clubs[Club].Names[man.Number - 1];
    public int Rating => (int)Math.Round(Enumerable.Range(0, 11).Average(Overall));

    public static readonly Call[] Plans = [Call.None, Call.Possession, Call.Counter, Call.Pressure, Call.LongBall];
}

// Before a match.
internal sealed class Chosen(Fixture fixture, int side, Action changed) : Eleven
{
    private Lineup Team => fixture.Teams[side];
    public override int Club => Team.Club;
    public override Shape Shape => Team.Shape;
    public override Call Plan => Team.Plan;
    public override Profile Man(int place) => Team.Players[place];
    public override Role Role(int place) => Team.Roles[place];
    public override Profile[] Bench => Team.Bench;

    public override void Reform(Shape shape) => Send(Team.In(shape));
    public override void Replan(Call plan) => Send(Team.With(plan));
    public override void Assign(int place, int role) => Send(Team.With(place, Duties(place)[role]));
    public override void Trade(int place, int other) => Send(Team.Swap(place, other));
    public override void Bring(int bench, int place) => Send(Team.Bring(place, Bench[bench]));
    public void Strongest() => Send(Team.Strongest());
    public void Usual() => Send(Lineup.Of(Club));

    private void Send(Lineup team)
    {
        fixture.Send(side, team);
        changed();
    }
}

// During a match. Every change is an order that the match obeys as soon as it goes on. A copy of the match obeys at once, to show what will come of it.
internal sealed class Playing(Match match, int side, Action<Command> order) : Eleven
{
    private Match shown = match.Snapshot();
    public override int Club => shown.Lineup(side).Club;
    public override Shape Shape => shown.Formation(side);
    public override Call Plan => shown.Strategy(side);
    public override Profile Man(int place) => shown.InPlace(side, place).Who;
    public override Role Role(int place) => shown.InPlace(side, place).Role;
    public override Profile[] Bench => shown.Lineup(side).Bench;
    public override bool Free(int bench) => shown.Available(side, bench);

    public int Mentality => shown.Mentality(side);
    public int Left => Match.MostChanges - shown.ChangesMade(side) - shown.Waiting(side).Length;
    public Player Player(int place) => shown.InPlace(side, place);
    // Who of the bench waits to replace the man in a place, or -1, and the other way round.
    public int Coming(int place)
    {
        int id = Player(place).Id;
        foreach (var (who, bench) in shown.Waiting(side)) if (who == id) return bench;
        return -1;
    }
    public bool Coming(Profile man)
    {
        foreach (var (_, bench) in shown.Waiting(side)) if (Bench[bench].Number == man.Number) return true;
        return false;
    }
    // The change that would help most now, or null.
    public (int Place, int Bench)? Fresher => shown.Fresher(side) is var (id, bench) && id >= 0 ? (shown.Players[id].Spot, bench) : null;

    public override void Reform(Shape shape) => Do(Match.Reform(shape));
    public override void Replan(Call plan) => Do(new() { Call = plan == Call.None ? Plan : plan });
    public override void Assign(int place, int role) => Do(Match.Assign(Player(place), role));
    public override void Trade(int place, int other) => Do(Match.Trade(Player(place), Player(other)));
    public override void Bring(int bench, int place) => Do(Match.Bring(bench, Player(place)));
    public void Bolder(int by) => Do(new() { Call = by > 0 ? Call.Bolder : Call.Calmer });

    // The match as it is now, when it has gone on meanwhile.
    public void Look() => shown = match.Snapshot();

    private void Do(Command what)
    {
        if (what.Call == Call.None) return;
        order(what);
        shown.Obey(side, what);
    }
}
