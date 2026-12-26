using Godot;
using FootballSim;
using System;

// The gamepad of whoever has a hand in it shakes at shots, tackles, the frame of the goal and goals.
internal sealed class Rumble
{
    public bool On = true;
    // A gamepad shakes: which one, and how hard its two motors turn.
    public event Action<int, float, float>? Shaken;
    private Match match = null!;
    private Controls[] players = [];

    // players: those who sit at this machine.
    public void Load(Match match, params Controls[] players) => (this.match, this.players) = (match, players);

    public void Shot(int player, bool power)
    {
        foreach (var who in players)
            if (match.Selected[who.Team] == player) Shake(who, .3f, power ? 1 : .35f, power ? .35f : .14f);
    }

    // The tackler feels it, and so does the man he meets.
    public void Tackle(int player)
    {
        foreach (var who in players)
            if (MathGame.Dist(match.Players[match.Selected[who.Team]].P, match.Players[player].P) < 1.8f) Shake(who, .5f, .55f, .18f);
    }

    public void Frame()
    {
        foreach (var who in players) Shake(who, .9f, .3f, .25f);
    }

    public void Goal(int team)
    {
        foreach (var who in players) Shake(who, .6f, who.Team == team ? 1 : .3f, who.Team == team ? .8f : .4f);
    }

    // The light motor buzzes and the heavy one thumps, both from 0 to 1.
    private void Shake(Controls who, float light, float heavy, float seconds)
    {
        if (!On || !who.Gamepad || who.Pad(players.Length > 1) is not (>= 0 and var pad)) return;
        Input.StartJoyVibration(pad, light, heavy, seconds);
        Shaken?.Invoke(pad, light, heavy);
    }
}
