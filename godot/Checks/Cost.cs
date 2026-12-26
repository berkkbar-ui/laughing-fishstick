using Godot;
using FootballSim;
using System;
using System.Linq;
using System.Collections.Generic;

// --cost=TICK or --cost=goal: how long this machine takes for one picture of the match at that tick, or of the scorer as he celebrates the first goal, at each
// quality, and what it drew. With --parts it also leaves out one thing after the other.
internal sealed class Cost : Checks
{
    private const int Warm = 4, Pictures = 9, Celebrating = 330;
    private readonly List<(int Quality, string Name, Action Without)> runs = [];
    private readonly List<double> graphics = [], ours = [];
    private readonly System.Diagnostics.Stopwatch clock = new();
    private int run, frame;

    public Cost(Game game, string when) : base(game)
    {
        Stills.Choose(game);
        game.Prepare(5);
        bool scored = false;
        game.match.Happened += e => scored |= e.Kind == Moment.Goal;
        if (!int.TryParse(when, out int until))
        {
            while (!scored) game.Step(null, null);
            until = game.match.Tick + Celebrating;
        }
        game.Enter(Game.Stage.Live);
        while (game.match.Tick < until)
        {
            game.Step(null, null);
            // The director follows the story of a goal from picture to picture.
            if (scored) game.Picture(1 / 120f, 0);
        }
        RenderingServer.ViewportSetMeasureRenderTime(game.GetViewport().GetViewportRid(), true);
        for (int quality = 0; quality <= (Game.Option("--upto") is string most ? int.Parse(most) : 2); quality++)
        {
            runs.Add((quality, "everything", () => { }));
            if (Game.Option("--parts") == null) continue;
            foreach (var (name, without) in game.Parts(quality)) runs.Add((quality, "without " + name, without));
        }
    }

    public override bool Stepping => false;
    public override bool Drawing => false;

    public override void Frame()
    {
        var view = Game.GetViewport().GetViewportRid();
        if (frame > Warm) graphics.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
        if (frame > Warm + Pictures)
        {
            GD.Print($"{Settings.Qualities[runs[run].Quality],-7} {runs[run].Name,-28} {Middle(graphics),7:F1} ms, of ours {Middle(ours):F2} ms, "
                + $"{RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draws, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame) / 1e6:F2} million triangles");
            Game.GetViewport().GetTexture().GetImage().SavePng($"user://cost-{run}.png");
            (frame, run) = (0, run + 1);
            graphics.Clear();
            ours.Clear();
        }
        if (run == runs.Count)
        {
            float Of(RenderingServer.RenderingInfo what) => RenderingServer.GetRenderingInfo(what) / 1e6f;
            GD.Print($"Memory: graphics {Of(RenderingServer.RenderingInfo.VideoMemUsed):F0} MB, of it textures {Of(RenderingServer.RenderingInfo.TextureMemUsed):F0} and buffers "
                + $"{Of(RenderingServer.RenderingInfo.BufferMemUsed):F0}; the engine {OS.GetStaticMemoryUsage() / 1e6:F0}, the code {GC.GetTotalMemory(true) / 1e6:F0}, the process {System.Environment.WorkingSet / 1e6:F0}");
            Finish(true);
            return;
        }
        if (frame++ == 0)
        {
            Game.settings.Quality.Value = runs[run].Quality;
            Game.Apply();
            runs[run].Without();
        }
        clock.Restart();
        Game.Picture(1 / 60f, 0);
        ours.Add(clock.Elapsed.TotalMilliseconds);
    }

    private static double Middle(List<double> values) => values.Order().ElementAt(values.Count / 2);
}
