using Godot;
using FootballSim;
using System;

public partial class KickOff
{
    private static readonly Color Ink = new("0a1425"), Ice = new("f6f9ff"), Lime = new("dafa47");
    private readonly CanvasLayer hud = new();
    private readonly Control menu = new(), scoreboard = new();
    private readonly Label[] rows = new Label[7];
    private Label heading = null!, subtitle = null!, hint = null!, score = null!, state = null!, clock = null!;
    private readonly Label[] clubBadges = new Label[2];
    private int cursor;
    private int RowCount => screen == Screen.Setup ? 7 : screen == Screen.Result ? 1 : 2;

    private static Label Text(Node parent, int x, int y, int width, int height, int size,
        string text, Color color, bool center = false)
    {
        var label = new Label
        {
            Position = new(x, y), Size = new(width, height), Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    private static void Box(Node parent, int x, int y, int w, int h, Color color) =>
        parent.AddChild(new ColorRect { Position = new(x,y), Size = new(w,h), Color = color });

    private void BuildHud()
    {
        AddChild(hud);
        hud.AddChild(scoreboard);
        Box(scoreboard, 46, 38, 548, 64, Ink);
        clock = Text(scoreboard, 46, 38, 126, 64, 23, "", Lime, true);
        clubBadges[0] = Text(scoreboard, 172, 38, 150, 64, 22, "", Ice, true);
        Box(scoreboard, 322, 38, 122, 64, Lime);
        score = Text(scoreboard, 322, 38, 122, 64, 28, "", Ink, true);
        clubBadges[1] = Text(scoreboard, 444, 38, 150, 64, 22, "", Ice, true);
        state = Text(scoreboard, 46, 102, 548, 42, 17, "", Ice, true);
        state.AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = new("16283eee") });
        hud.AddChild(menu);
        Box(menu, 48, 45, 590, 810, new Color("091425f5"));
        Box(menu, 48, 45, 590, 6, Lime);
        Text(menu, 88, 75, 490, 36, 17, "11  v  11      /      EXHIBITION", Lime);
        heading = Text(menu, 84, 111, 514, 85, 58, "", Ice);
        subtitle = Text(menu, 88, 195, 510, 40, 20, "", new Color("bfd2ed"));
        for (int i = 0; i < rows.Length; i++)
        {
            var label = Text(menu, 88, 250 + 67*i, 510, 58, 21, "", Ice, true);
            rows[i] = label;
            int index = i;
            label.MouseFilter = Control.MouseFilterEnum.Stop;
            label.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            label.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true } mouse &&
                    mouse.ButtonIndex is MouseButton.Left or MouseButton.Right)
                {
                    cursor = index;
                    Activate(mouse.ButtonIndex == MouseButton.Left ? 1 : -1);
                }
            };
        }
        hint = Text(menu, 88, 731, 518, 96, 16, "", new Color("c8d8ec"));
    }

    private void SelectRow(int delta)
    {
        cursor = (cursor + delta + RowCount) % RowCount;
        RefreshMenu();
    }

    private void Activate(int delta)
    {
        if (screen == Screen.Result || (screen == Screen.Pause && cursor == 1)) { Preview(); return; }
        if (screen == Screen.Pause || cursor == 6) { StartGame(); return; }
        if (cursor == 0) local = !local;
        if (cursor == 5) regulation = !regulation;
        if (cursor is >= 1 and <= 4)
        {
            int team = (cursor - 1) / 2;
            if (cursor % 2 == 1)
            {
                do teams[team] = (teams[team] + delta + Clubs.Length) % Clubs.Length;
                while (teams[team] == teams[1 - team]);
            }
            else shapes[team] = (shapes[team] + delta + 3) % 3;
        }
        Preview(cursor);
    }

    private void RefreshMenu()
    {
        menu.Visible = screen != Screen.Live;
        scoreboard.Visible = screen != Screen.Setup;
        if (screen == Screen.Live) return;
        bool setup = screen == Screen.Setup;
        heading.Text = setup ? "KICK OFF" : screen == Screen.Result ? "FULL TIME" : "PAUSED";
        subtitle.Text = setup ? "Match settings" : $"{Clubs[teams[0]]}   {match.Teams[0].Goals}  –  {match.Teams[1].Goals}   {Clubs[teams[1]]}";
        string[] options = setup ? [
            local ? "Local  /  Two players" : "Offline  /  Player vs CPU",
            "Home     •     " + Clubs[teams[0]], "Home formation     " + Formations[shapes[0]],
            "Away     •     " + Clubs[teams[1]], "Away formation     " + Formations[shapes[1]],
            regulation ? "45 minute halves" : "3 minute halves", "PLAY MATCH"
        ] : screen == Screen.Pause ? ["RESUME", "Back to setup"] : ["Back to setup"];
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].Visible = i < options.Length;
            if (!rows[i].Visible) continue;
            bool selected = cursor == i;
            rows[i].Text = setup && i < 6 ? "‹       " + options[i] + "       ›" : options[i];
            rows[i].AddThemeColorOverride("font_color", selected ? Ink : Ice);
            rows[i].AddThemeStyleboxOverride("normal", new StyleBoxFlat { BgColor = selected ? Lime : new Color("1a3049") });
        }
        hint.Text = setup ? "Arrows / D-pad    Select and change\nEnter / A    Confirm       C / Back    Camera\nEsc / Start    Pause during play"
            : "Pass   J / A      Shoot   K / B      Through   L / Y\nLoft   U / X      Tackle   I / RB      Switch   O / LB\nSprint   Shift / RT      Jockey   Ctrl / LT";
    }

    private void UpdateScore(int rig)
    {
        var a = match.Teams[0]; var b = match.Teams[1];
        int seconds = (int)(60 * match.Minute);
        clock.Text = $"{seconds/60:00}:{seconds%60:00}";
        score.Text = $"{a.Goals} – {b.Goals}";
        string phase = match.State switch
        {
            Phase.KickOff => "KICK OFF", Phase.Goal => "GOAL", Phase.GoalKick => "GOAL KICK",
            Phase.FreeKick => "FREE KICK", Phase.Throw => "THROW-IN", Phase.Interval => "INTERVAL",
            Phase.Play => match.Remaining <= match.Added ? "ADDED TIME" : match.Period < 2 ? $"HALF {match.Period+1}" : "EXTRA TIME",
            _ => match.State.ToString().ToUpperInvariant()
        };
        state.Text = match.State == Phase.Shootout || a.Kicks + b.Kicks > 0
            ? $"PENALTIES    {a.Penalties} – {b.Penalties}     /     Aim up or down"
            : $"{phase}      /      {Cameras[rig]}      /      {(local ? "Local" : "vs CPU")}";
    }
}
