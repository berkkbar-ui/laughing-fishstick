using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// The help with passes, in some thousand moments of real matches that somebody with the eight directions of a keyboard plays on (tools/Lab/Passes.cs).
// The limits lie between what it was like before there was this help and what it does now: "before" stands beside them.
public class Assistance(ITestOutputHelper log)
{
    private static readonly Lazy<Passes.Result[]> played = new(() => Passes.Measure(8, 0));

    private Passes.Result[] Some(string what, string kind)
    {
        Passes.Result[] some = [.. played.Value.Where(r => r.Case == what && r.Kind == kind)];
        log.WriteLine($"{what} {kind}: {some.Length} passes, his {Passes.Share(some, r => r.End == Passes.End.Him):F1} %, an opponent's {Passes.Share(some, r => r.End == Passes.End.Opponent):F1} %");
        return some;
    }

    [Theory]
    [InlineData("pass", 10, 88)]        // before: 6.8 % and 93 %
    [InlineData("through", 24, 74)]     // before: 30 % and 64 %
    [InlineData("chipped", 35, 48)]     // before: 40 % and 38 %
    [InlineData("loft", 20, 72)]        // before: 32 % and 55 %
    public void AnOpenManGetsWhatIsPointedRoughlyAtHim(string kind, double lost, double his)
    {
        var some = Some("open", kind);
        Assert.True(Passes.Share(some, r => r.End == Passes.End.Opponent) < lost, "too many go to the other side");
        Assert.True(Passes.Share(some.Where(r => r.Chosen), r => r.End == Passes.End.Him) > his, "he should get what is meant for him");
    }

    [Theory]
    [InlineData("through", 46)]         // before: 46 %
    [InlineData("chipped", 46)]         // before: 34 %
    [InlineData("loft", 43)]            // before: 39 %
    public void WhatIsPointedAtNobodyFails(string kind, double his) =>
        Assert.True(Passes.Share(Some("wide", kind), r => r.End == Passes.End.Him) < his, "help should not save a ball that is pointed past everybody");

    [Theory]
    [InlineData("marked", "through", 40)]      // before: 23 %
    [InlineData("marked", "chipped", 32)]      // before: 12 %
    [InlineData("marked", "loft", 25)]         // before: 5 %
    [InlineData("blocked", "through", 43)]     // before: 23 %
    public void HelpMakesNoRoomWhereThereIsNone(string what, string kind, double his) =>
        Assert.True(Passes.Share(Some(what, kind), r => r.End == Passes.End.Him) < his, "a man who is marked, or behind an opponent, should stay hard to find");

    // Before, the ball came at 8.7 and 6.3 metres a second, 3 % and none of them faster than 12, and lay 0.53 and 0.43 m off him after his first touch.
    [Theory]
    [InlineData("through", 9)]
    [InlineData("loft", 9)]
    public void WhatArrivesIsNoHarderToControl(string kind, double speed)
    {
        var his = Some("open", kind).Where(r => r.End == Passes.End.Him).ToArray();
        log.WriteLine($"{his.Average(r => r.Speed):F1} m/s, {Passes.Share(his, r => r.Speed > 12):F1} % fast, {his.Average(r => r.Away):F2} m off him, kept {Passes.Share(his, r => r.Kept):F1} %");
        Assert.True(his.Average(r => r.Speed) < speed && Passes.Share(his, r => r.Speed > 12) < 3, "he should not have to stop a shot");
        Assert.True(his.Average(r => r.Away) < .62 && Passes.Share(his, r => r.Kept) > 84, "his first touch should keep it near him");
    }

    [Theory]
    [InlineData(Act.Pass)]
    [InlineData(Act.Through)]
    [InlineData(Act.Loft)]
    public void TheMarkOnTheScreenIsTheManWhoGetsIt(Act act)
    {
        foreach (var mate in Mates)
        {
            var m = Carrier(11, V.Zero);
            var stick = V.Normalize(mate);
            int marked = m.PreviewTarget(9, stick, .4f, Assist.Assisted, act);
            for (int i = 0; i < 60 && m.Receiver < 0; i++) m.Step(new Command { Action = i == 0 ? act : Act.None, Power = .4f, Move = stick }, new Command());
            Assert.Equal(marked, m.Receiver);
        }
    }
}
