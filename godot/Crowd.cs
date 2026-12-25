using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// What the stands call out: the chants of both clubs, and a roar, a groan, a jeer and applause when the match gives reason to. Most of the people are
// at home, and the visitors' supporters sound far away. The murmur of the stadium underneath is StadiumAudio's.
internal sealed class Crowd
{
    private static readonly string[] Calls = ["Roar", "Groan", "Jeer", "Applause"];
    private readonly Dictionary<string, AudioStreamPlayer> calls = [];
    private readonly AudioStreamPlayer3D[] chants = new AudioStreamPlayer3D[2];
    // How loud each chant is now and shall become, from 0 to 1.
    private readonly float[] heard = new float[2], wanted = new float[2];
    private readonly Random chance = new();
    private Match match = null!;
    // Seconds until the next chant, and until the present one ends.
    private float next, left;

    public float Level = .8f;
    // The call or the club whose chant begins, for the tests.
    public event Action<string>? Called;

    public Crowd(Node parent)
    {
        foreach (string name in Calls) parent.AddChild(calls[name] = new AudioStreamPlayer { Stream = GD.Load<AudioStream>($"res://sounds/{name}.ogg"), MaxPolyphony = 2 });
        // The home side sings in the stand across from the camera, the visitors in their corner beside it.
        for (int t = 0; t < 2; t++)
            parent.AddChild(chants[t] = new AudioStreamPlayer3D { Position = t == 0 ? new(-25, 12, -60) : new(45, 12, -60), UnitSize = 110, MaxDb = 0, AttenuationFilterDb = 0 });
    }

    // known: the match as far as it is certain.
    public void Load(Match known, Fixture fixture)
    {
        match = known;
        known.Happened += Hear;
        for (int t = 0; t < 2; t++)
        {
            chants[t].Stop();
            chants[t].Stream = GD.Load<AudioStream>($"res://sounds/{fixture.Club(t).Name}.ogg");
            heard[t] = wanted[t] = 0;
        }
        (next, left) = (4, 0);
    }

    // side: whose people call. The visitors are few.
    private void Call(string name, int side, float loud = 0)
    {
        if (Level <= 0) return;
        calls[name].VolumeDb = Mathf.LinearToDb(Level) + loud - (side == 0 ? 5 : 17);
        calls[name].Play();
        Called?.Invoke(name);
    }

    private void Hear(Incident e)
    {
        int team = e.Player / 11;
        switch (e.Kind)
        {
            case Moment.Goal:
                int scorers = match.OwnGoal ? 1 - team : team;
                Call("Roar", scorers, 3);
                if (scorers == 1) Call("Groan", 0, -2);
                Hush();
                // They sing about it once the roar has died down.
                (wanted[scorers], next) = (0, 6);
                favour = scorers;
                break;
            case Moment.Save:
                // The keeper's own people applaud. Those of the shooter groan.
                Call("Groan", 1 - team);
                Call("Applause", team, -3);
                break;
            case Moment.Miss:
                Call("Groan", team);
                break;
            case Moment.Foul:
                if (team == 1) Call("Jeer", 0, -5);
                break;
            case Moment.Yellow or Moment.Red:
                Call("Jeer", team == 1 ? 0 : 1);
                if (team == 0) Call("Jeer", 0, -3);
                break;
            case Moment.Penalty:
                Call(team == 0 ? "Roar" : "Jeer", 0);
                break;
            case Moment.Offside:
                Call("Groan", team, -6);
                break;
            case Moment.Corner:
                Call("Applause", team, -4);
                break;
            case Moment.HalfTime or Moment.FullTime:
                bool losing = match.Teams[0].Goals < match.Teams[1].Goals;
                Call("Applause", 0);
                if (losing) Call("Jeer", 0, -6);
                Hush();
                break;
        }
    }
    // Whose chant comes next, or -1.
    private int favour = -1;

    private void Hush() => (wanted[0], wanted[1], left) = (0, 0, 0);

    // pressure: how near the ball is to a goal, from 0 to 1.
    public void Update(float dt, float pressure, bool singing)
    {
        if (singing) (next, left) = (next - dt, left - dt);
        else Hush();
        if (left <= 0) wanted[0] = wanted[1] = 0;
        // One end sings at a time: mostly the home side's, and whoever attacks.
        if (next <= 0 && singing && left <= 0)
        {
            int side = favour >= 0 ? favour : chance.NextSingle() < (match.Last / 11 == 0 ? .8f : .5f) ? 0 : 1;
            favour = -1;
            wanted[side] = 1;
            left = chance.Next(1, 3) * 18.56f - .5f;
            next = left + 8 + 22 * chance.NextSingle();
            chants[side].Play();
            Called?.Invoke("Chant " + side);
        }
        for (int t = 0; t < 2; t++)
        {
            heard[t] = Mathf.MoveToward(heard[t], wanted[t], dt * (wanted[t] > heard[t] ? 1.5f : .8f));
            float loud = heard[t] * Level <= 0 ? -80 : Mathf.LinearToDb(heard[t] * Level) - (t == 0 ? 13 : 20) + 5 * pressure;
            // The engine keeps every change of a sounding voice until the next picture.
            if (chants[t].VolumeDb != loud) chants[t].VolumeDb = loud;
            if (heard[t] <= 0 && chants[t].Playing) chants[t].Stop();
        }
    }

    public void Stop()
    {
        foreach (var call in calls.Values) call.Stop();
        foreach (var chant in chants) chant.Stop();
    }
}
