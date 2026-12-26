using Godot;
using FootballSim;
using System;
using System.Linq;
using System.Collections.Generic;

// --meet=host:CODE on one machine and --meet=guest:CODE on another: the two find each other at Epic Online Services and play a whole match with
// random buttons. --leave=N lets this side leave after N ticks. The other one, started with --alone, then has to finish against the computer.
internal sealed class Meet : Checks
{
    private const double Patience = 600;
    private readonly bool host;
    private readonly string code;
    private readonly int leave = Game.Option("--leave") is string ticks ? int.Parse(ticks) : int.MaxValue;
    private readonly Monkey hands;
    private readonly ulong begun = Time.GetTicksMsec();
    private Netplay? line;
    private int waits, tries;
    private double frames, slowest, trip;

    public Meet(Game game, string who) : base(game)
    {
        (host, code) = (who.StartsWith("host"), who[(who.IndexOf(':') + 1)..]);
        hands = new(host ? 1 : 2);
        game.audio.Stop();
        game.Enter(Game.Stage.Menu, Menu.Page.Online);
    }

    private double Elapsed => (Time.GetTicksMsec() - begun) / 1000.0;

    public override Command? Order(Match match) => hands.Next();

    public override void Stepped(Match match)
    {
        // The first tick can come before the first picture.
        var line = Game.online.Line!;
        if (line.Waiting) waits++;
        trip = Math.Max(trip, line.Trip);
        if (match.Tick != leave) return;
        GD.Print($"PASS left on purpose at tick {match.Tick}");
        Game.online.Leave();
        Finish(true);
    }

    public override void Frame()
    {
        var online = Game.online;
        frames++;
        if (line == null)
        {
            if (online.Line?.World != null)
            {
                line = online.Line;
                GD.Print($"PASS the match begins after {Elapsed:F0} s: {Game.playing.Club(0).Name} against {Game.playing.Club(1).Name}, this side has team {line.Team + 1}");
                frames = 0;
            }
            else if (Elapsed > Patience) End(false, $"nobody came. {online.Status}");
            // The other one may not have opened the match yet.
            else if (!online.Busy && Elapsed > tries * 3)
            {
                if (online.Trouble.StartsWith("This build")) { End(false, online.Trouble); return; }
                if (online.Trouble != "") GD.Print($"     {online.Trouble}");
                tries = (int)(Elapsed / 3) + 1;
                if (host) online.Open(code); else online.Join(code);
                if (online.Busy) Game.menu.Open(Menu.Page.Room);
            }
            // As soon as the other one's team is there, ready by the button for it.
            else if (online.Room is { Theirs: not null, Ready: false }) Game.menu.Input(Key.None, JoyButton.Start);
            return;
        }
        slowest = Math.Max(slowest, Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000);
        if (Game.stage == Game.Stage.Menu) End(false, online.Status);
        else if (Game.stage == Game.Stage.Result && leave < int.MaxValue) End(false, $"the match was over before tick {leave}");
        else if (Game.stage == Game.Stage.Result)
        {
            var end = line.Settled!;
            End(line.Link == (Game.Option("--alone") == null ? Link.Playing : Link.Lost), $"{line.Link} at the last whistle, {end.Teams[0].Goals} - {end.Teams[1].Goals}, checksum {end.Checksum():x8} at tick {end.Tick}, "
                + $"{line.Rollbacks} corrections of {line.Replayed / Math.Max(1.0, line.Rollbacks):F1} ticks, at most {trip * 1000:F0} ms there and back, stood still for {waits / 120.0:F1} s, "
                + $"the slowest frame took {slowest:F1} ms");
        }
    }

    private void End(bool passed, string what)
    {
        GD.Print($"{(passed ? "PASS" : "FAIL")} {what}");
        Game.online.Leave();
        Finish(passed);
    }
}
