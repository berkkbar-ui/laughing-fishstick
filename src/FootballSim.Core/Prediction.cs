using System;
using System.Collections.Generic;

namespace FootballSim
{
    public sealed partial class Match
    {
        public Match Snapshot()
        {
            var m = (Match)MemberwiseClone();
            m.Players = Array.ConvertAll(Players, p => p.Copy());
            m.Teams = Array.ConvertAll(Teams, t => t.Copy());
            m.Selected = (int[])Selected.Clone();
            m.chaser = (int[])chaser.Clone();
            m.cover = (int[])cover.Clone();
            m.orders = (Command[])orders.Clone();
            m.manned = (bool[])manned.Clone();
            m.Level = (int[])Level.Clone();
            m.nextRun = (int[])nextRun.Clone();
            m.nextOverlap = (int[])nextOverlap.Clone();
            m.giveGoFrom = (int[])giveGoFrom.Clone();
            m.giveGoUntil = (int[])giveGoUntil.Clone();
            m.Contacted = null;
            m.Log = null;
            return m;
        }
    }

    public readonly struct Frame
    {
        public readonly int Tick;
        public readonly Command Home, Away;
        public Frame(int tick, Command home, Command away)
        {
            Tick = tick;
            Home = home;
            Away = away;
        }
    }

    public sealed class Prediction
    {
        readonly Queue<Frame> pending = new Queue<Frame>();
        int confirmed = -1;
        public Match World { get; private set; }

        public Prediction(Match initial)
        {
            World = initial.Snapshot();
        }

        public void Advance(Frame f)
        {
            if (f.Tick != World.Tick + 1 || World.State == Phase.Finished)
                throw new InvalidOperationException("Input outside active tick");
            pending.Enqueue(f);
            World.Step(f.Home, f.Away);
        }

        public void Reconcile(Match authority)
        {
            if (authority.Tick <= confirmed)
                return;
            confirmed = authority.Tick;
            World = authority.Snapshot();
            while (pending.Count > 0 && pending.Peek().Tick <= confirmed)
                pending.Dequeue();
            foreach (Frame f in pending)
                World.Step(f.Home, f.Away);
        }
    }
}
