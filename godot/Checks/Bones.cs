using Godot;
using FootballSim;
using System;
using System.Linq;
using System.Collections.Generic;

// --bones=FROM:TO: writes where every joint of the 22 players and the ball are, sixty times a second from one tick of a match to another. tools/motion.py draws and
// measures them, which takes seconds instead of the hours of a film.
internal sealed class Bones(Game game, string span) : Checks(game)
{
    public override bool Stepping => false;
    public override bool Drawing => false;

    public override void Frame()
    {
        int from = int.Parse(span.Split(':')[0]), to = int.Parse(span.Split(':')[1]);
        Stills.Choose(Game);
        Game.Prepare();
        Game.Enter(Game.Stage.Live);
        while (Game.match.Tick < from - 60) Game.Step(null, null);
        using var file = FileAccess.Open("user://bones.bin", FileAccess.ModeFlags.Write);
        while (Game.match.Tick < to && Game.match.State != Phase.Finished)
        {
            Game.Step(null, null);
            if (Game.match.Tick % 2 == 1) continue;
            Game.Picture(1 / 60f, 0);
            if (Game.match.Tick < from) continue;
            for (int i = 0; i < 22; i++)
                for (int b = 0; b < Bone.Count; b++) Put(Game.cast.People[i].Place(b));
            Put(Game.cast.Ball);
            var bodies = Game.tape.Read(Game.tape.Now).A.Bodies;
            for (int i = 0; i < 22; i++)
            {
                file.StoreFloat(bodies[i].Speed);
                file.StoreFloat((int)bodies[i].Contact + (bodies[i].Contact != Touch.None ? 0 : bodies[i].Fall is >= 0 and < 2 ? 100 : 0));
            }
        }
        Finish(true);
        void Put(Vector3 v) { file.StoreFloat(v.X); file.StoreFloat(v.Y); file.StoreFloat(v.Z); }
    }
}
