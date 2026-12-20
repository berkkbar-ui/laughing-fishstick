using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using V = Godot.Vector2;

public partial class KickOff
{
    private static readonly Color Ink = new("071018"), Ice = new("f7fbff"), Lime = new("d6ff4a"),
        Muted = new("b7c9d8"), Stroke = new("c5ddf04a"), Glass = new("07111ee8");
    private static readonly string[] Short = ["HBR","ATL","UNI","ROV"];
    internal static readonly string[] Names = ["Reed","Okafor","Costa","Ishikawa","Bennett","Silva",
        "Navarro","Arslan","Doyle","Vega","Bako","Novak","Santos","Kane","Idris","Paz",
        "Andersen","Keller","Torres","Aydin","Park","Sato"];
    private static readonly Color[] Trim = [new("0c1b3d"),new("fff3e3"),new("162f31"),new("fceaff")];
    private readonly Control overlay = new() { Size = new(1600,900) };
    private readonly List<(Rect2 rect,int row,int delta)> targets = new();
    private Font title = null!, bold = null!;
    private int cursor;
    private static readonly string[] Levels = ["BEGINNER","AMATEUR","PROFESSIONAL","WORLD CLASS"];
    private int difficulty = 2;
    private int RowCount => screen == Screen.Setup ? 8 : screen == Screen.Result ? 1 : 2;

    private void BuildHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(overlay);
        var font = ThemeDB.FallbackFont;
        bold = new FontVariation { BaseFont = font, VariationEmbolden = .62f };
        title = new FontVariation { BaseFont = font, VariationEmbolden = 1.24f,
            VariationTransform = new Transform2D(new(1,0),new(-.17f,1),V.Zero) };
        overlay.Draw += DrawHud;
        overlay.GuiInput += e =>
        {
            if (options || screen == Screen.Live || e is not InputEventMouseButton { Pressed: true } mouse) return;
            foreach (var item in targets)
            {
                if (!item.rect.HasPoint(mouse.Position)) continue;
                cursor = item.row;
                if (item.delta == 0) RefreshMenu();
                else Activate(mouse.ButtonIndex == MouseButton.Right ? -1 : item.delta);
                return;
            }
        };
    }

    private void SelectRow(int delta)
    {
        cursor = (cursor + delta + RowCount) % RowCount;
        RefreshMenu();
    }

    private void Activate(int delta)
    {
        if (screen == Screen.Result || (screen == Screen.Pause && cursor == 1)) { Preview(); return; }
        if (screen == Screen.Pause || cursor == 7) { StartGame(); return; }
        if (cursor == 6) difficulty = (difficulty + delta + 4) % 4;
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

    private void RefreshMenu() => overlay.QueueRedraw();
    private void Rect(float x,float y,float w,float h,Color c) => overlay.DrawRect(new(x,y,w,h),c);
    private void Line(V a,V b,Color color,float width = 1.5f) => overlay.DrawLine(a,b,color,width,true);
    private void Dot(V center,float r,Color c) => overlay.DrawCircle(center,r,c,true,-1,true);
    private void Txt(string text,float x,float baseline,int size,Color color,float width = 0,Font? face = null) =>
        overlay.DrawString(face ?? bold,new(x,baseline),text,width>0 ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            width>0 ? width : -1,size,color);

    private void Card(float x,float y,float w,float h,Color color,float radius = 12)
    {
        Rect(x+radius,y,w-2*radius,h,color);
        Rect(x,y+radius,radius,h-2*radius,color);
        Rect(x+w-radius,y+radius,radius,h-2*radius,color);
        for (int i=0;i<4;i++)
        {
            float a = i*Mathf.Pi/2;
            var center = new V(i is 0 or 3 ? x+w-radius : x+radius, i<2 ? y+h-radius : y+radius);
            var corners = new V[10];
            corners[0] = center;
            for(int j=0;j<=8;j++) corners[j+1] = center + V.FromAngle(a+j*Mathf.Pi/16)*radius;
            overlay.DrawColoredPolygon(corners,color);
        }
    }

    private void Crest(int club,V pos,float scale)
    {
        Color c = Kits[club], trim = Trim[club];
        void Shape(Color color,float size,params V[] path)
        {
            for(int k=0;k<path.Length;k++) path[k]=pos+path[k]*scale*size;
            overlay.DrawColoredPolygon(path,color);
        }
        V[] shape = [new(-49,-39),new(0,-55),new(49,-39),new(44,16),new(28,39),new(0,58),new(-28,39),new(-44,16)];
        Shape(Ice,1.03f,(V[])shape.Clone());
        Shape(trim,.965f,(V[])shape.Clone());
        Shape(c,.86f,shape);
        switch (club)
        {
            case 0:
                Shape(Ice,1,new(-26,8),new(0,-31),new(0,8));
                Shape(Ice,1,new(6,-19),new(26,8),new(6,8));
                Shape(trim,1,new(-28,13),new(28,13),new(16,23),new(-16,23));
                break;
            case 1:
                Shape(trim,1,new(-32,19),new(-1,-29),new(31,19),new(14,19),new(-1,-5),new(-16,19));
                Shape(trim,1,new(-7,19),new(0,9),new(7,19));
                break;
            case 2:
                Shape(trim,1,new(-21,-23),new(-8,-23),new(-8,10),new(0,16),new(8,10),new(8,-23),
                    new(21,-23),new(21,17),new(0,31),new(-21,17));
                break;
            default:
                Shape(trim,1,new(5,-29),new(-22,5),new(-3,5),new(-9,31),new(23,-8),new(6,-8),new(20,-29));
                break;
        }
    }

    private void DrawHud()
    {
        targets.Clear();
        if(options){SettingsPanel();return;}
        if (screen == Screen.Setup) SetupPanel();
        else if (screen == Screen.Live) Broadcast();
        else PausePanel();
    }

    private void SetupPanel()
    {
        Rect(0,0,1600,900,new Color("02091caa"));
        for(int i=0;i<3;i++)
        {
            float x = 99+i*19;
            overlay.DrawColoredPolygon([new(x,55),new(x+13,55),new(x-10,99),new(x-23,99)],Lime);
        }
        Txt(ProjectSettings.GetSetting("application/config/version").AsString(),480,96,21,Lime,190);
        Txt("KICK OFF",166,101,61,Ice,0,title);
        Txt("F1   •   SETTINGS",1232,88,20,Ice,294);
        Line(new(76,134),new(1524,134),Stroke);
        Pills(76,161,0,"OPPONENT","CPU","PLAYER 2",local);
        Pills(976,161,5,"HALF LENGTH","3 MIN","45 MIN",regulation);
        TeamPanel(0,76);
        TeamPanel(1,890);
        Dot(new(800,462),47,new Color("0b1529ee"));
        Txt("VS",750,475,34,Lime,100,title);
        Txt($"KEYS   WASD move  ·  Shift sprint  ·  {home.Bindings[0]} pass  ·  {home.Bindings[3]} shoot  ·  {home.Bindings[1]} through  ·  {home.Bindings[2]} loft  ·  {home.Bindings[4]} tackle  ·  {home.Bindings[5]} switch",0,730,15,Muted,1600);
        Txt("PAD   L-stick move  ·  RT sprint  ·  A pass  ·  B shoot  ·  Y through  ·  X loft  ·  RB tackle  ·  LB switch",0,748,15,Muted,1600);
        Prompt(80,809,"↑ ↓","Navigate");
        Prompt(297,809,"← →","Change");
        Prompt(1239,809,"ENTER / A","Select");
        Card(650,161,300,54,cursor==6?new Color("334b62"):Glass,27);
        Txt("DIFFICULTY   "+Levels[difficulty],650,194,17,cursor==6?Lime:Ice,300);
        targets.Add((new(650,161,300,54),6,1));
        ActionBox(571,753,458,83,7,"KICK OFF    ›");
    }

    private void Pills(int x,int y,int row,string text,string first,string second,bool right)
    {
        Txt(text,x,y+36,18,cursor==row?Lime:Muted);
        Card(x+166,y,382,54,Glass,27);
        for(int i=0;i<2;i++)
        {
            int left=x+170+i*188;
            bool active=(i==1)==right;
            if(active) Card(left,y+4,186,46,cursor==row?Lime:Ice,23);
            Txt(i==0?first:second,left,y+34,18,active?Ink:Ice,186);
            targets.Add((new(left,y,188,54),row,active?0:1));
        }
    }

    private void TeamPanel(int t,int x)
    {
        int club=teams[t], row=1+t*2;
        Color color=Kits[club];
        Card(x,250,634,461,Glass,18);
        Rect(x+17,250,600,5,color);
        Txt(t==0?"HOME     /     P1":local?"AWAY     /     P2":"AWAY     /     CPU",x+33,299,18,Muted);
        Dot(new(x+545,292),13,color);
        Dot(new(x+581,292),14,Muted);
        Dot(new(x+581,292),12,Trim[club]);
        Card(x+24,315,586,115,cursor==row?new Color("334b62"):new Color(color,.12f));
        Crest(club,new(x+100,372),.76f);
        Txt(Clubs[club].ToUpperInvariant(),x+179,389,45,Ice,0,title);
        Arrows(x,315,115,row);
        Field(new Rect2(x+120,447,394,186),new Color("83afa865"));
        var lines = shapes[t] switch { 0 => new[]{1,4,3,3}, 1 => new[]{1,4,4,2}, _ => new[]{1,3,5,2} };
        for(int line=0;line<4;line++)
        for(int slot=0;slot<lines[line];slot++)
        {
            var point=new V(x+317+(t==0?1:-1)*(-167+line*108),
                447+(slot+.5f)*186/lines[line]);
            Dot(point,10,Ice);
            Dot(point,8,line==0 ? KeeperColor(t) : color);
        }
        if(cursor==row+1) Card(x+24,645,586,54,new Color("334b62"));
        Txt("FORMATION      "+Formations[shapes[t]],x,680,21,cursor==row+1?Lime:Ice,634);
        Arrows(x,645,54,row+1);
    }

    private void Arrows(int x,int y,int height,int row)
    {
        for(int i=0;i<2;i++)
        {
            int left=x+24+i*293;
            targets.Add((new(left,y,293,height),row,i==0?-1:1));
            Txt(i==0?"‹":"›",x+22+536*i,y+height*.5f+10,30,cursor==row?Lime:Muted,54);
        }
    }

    private void Prompt(int x,int y,string key,string label)
    {
        int width=key.Length*11+30;
        Card(x,y-31,width,43,Glass,9);
        Txt(key,x,y-2,17,Ice,width);
        Txt(label,x+width+13,y,18,Ice);
    }

    private void ActionBox(int x,int y,int w,int h,int row,string text)
    {
        Card(x,y,w,h,cursor==row?Lime:Glass,14);
        Txt(text,x,y+h*.5f+12,32,cursor==row?Ink:Ice,w,title);
        targets.Add((new(x,y,w,h),row,1));
    }

    private void PausePanel()
    {
        Rect(0,0,1600,900,new Color("020819b9"));
        Card(435,151,730,598,Glass,20);
        bool done=screen==Screen.Result;
        var a=match.Teams[0]; var b=match.Teams[1];
        Txt(done?"FULL TIME":"PAUSED",435,243,49,Ice,730,title);
        Crest(teams[0],new(579,341),.83f);
        Crest(teams[1],new(1021,341),.83f);
        Txt($"{a.Goals}  –  {b.Goals}",435,366,64,Lime,730,title);
        Txt(a.Kicks+b.Kicks>0?$"Penalties    {a.Penalties}  –  {b.Penalties}":
            $"{Clubs[teams[0]]}     /     {Clubs[teams[1]]}",435,449,23,Ice,730);
        if(done){Txt($"Passes   {a.Completed}/{a.Attempts} – {b.Completed}/{b.Attempts}     Fouls   {a.Fouls} – {b.Fouls}      •     R   Rematch",435,572,18,Ice,730);
        Txt($"Shots    {a.Shots} – {b.Shots}       •       Saves    {a.Saves} – {b.Saves}",435,521,20,Muted,730);}
        else
        {
            Txt($"{home.Bindings[0]} / A   Pass      {home.Bindings[3]} / B   Shoot      {home.Bindings[1]} / Y   Through      {home.Bindings[2]} / X   Loft",435,493,18,Muted,730);
            Txt($"{home.Bindings[4]} / RB   Tackle      {home.Bindings[5]} / LB   Switch     F1   Settings",435,525,18,Muted,730);
            ActionBox(524,552,552,70,0,"RESUME");
        }
        ActionBox(524,639,552,70,done?0:1,"MATCH SETUP");
    }

    private void Field(Rect2 pitch,Color color)
    {
        var mid=pitch.GetCenter();
        overlay.DrawRect(pitch,color,false,1.5f);
        Line(new(mid.X,pitch.Position.Y),new(mid.X,pitch.End.Y),color);
        overlay.DrawArc(mid,pitch.Size.Y*.15f,0,Mathf.Tau,48,color,1.5f,true);
        Dot(mid,2,color);
        foreach(int side in new[]{-1,1})
        {
            float x=mid.X+side*pitch.Size.X*.5f;
            var width=pitch.Size.X*.155f;
            overlay.DrawRect(new(x-(side==1?width:0),mid.Y-pitch.Size.Y*.29f,width,pitch.Size.Y*.58f),color,false,1.5f);
        }
    }

    private static Color KeeperColor(int t) => new(t==0?"0deaa6":"ff79b8");

    private void Broadcast()
    {
        int seconds=match.Clock<=240 && match.State==Phase.KickOff ? (match.Period<2?match.Period*45:90+15*(match.Period-2))*60 : (int)(match.Minute*60);
        bool added=match.Added>0 && match.Remaining<=match.Added;
        Card(36,28,492,68,Glass,16);
        Txt($"{seconds/60:00}:{seconds%60:00}",40,76,26,Lime,125);
        for(int t=0;t<2;t++)
        {
            int x=t==0?165:397;
            Rect(x,33,115,61,Kits[teams[t]].Darkened(.38f));
            Rect(t==0?x:x+108,33,7,61,Kits[teams[t]]);
            Txt(Short[teams[t]],x,73,25,Ice,115,title);
            Rect(280+58*t,33,57,61,Ice);
            Txt($"{match.Teams[t].Goals}",280+58*t,74,28,Ink,57,title);
        }
        string period=match.Period<2?$"H{match.Period+1}":$"ET{match.Period-1}";
        if(added) period += "   +"+Math.Ceiling(match.Added*45.0/((regulation?2700:180)*120));
        string label=match.State switch
        {
            Phase.Shootout => $"PEN   {match.Teams[0].Penalties} – {match.Teams[1].Penalties}",
            Phase.Play => match.Advantage?"ADVANTAGE":period,
            Phase.KickOff => "KICK OFF", Phase.Goal => "GOAL", Phase.Penalty => "PENALTY • SHOOT", Phase.Interval => match.IntervalTitle,
            Phase.GoalKick => "GOAL KICK", Phase.FreeKick => "FREE KICK",
            _ => match.State.ToString().ToUpperInvariant()
        };
        Card(40,99,236,39,Glass,8);
        Txt(label,40,125,17,Ice,236);
        if(match.State==Phase.Penalty || match.State==Phase.Shootout)Txt("AIM  ↑ ↓     RELEASE SHOOT TO STRIKE",390,160,22,Ice,820);
        if(Replaying)
        {
            Card(1298,34,255,56,Lime);
            Txt("REPLAY  •  ENTER / A",1298,71,21,Ink,255,title);
            Rect(1308,94,235*(1-replayTicks/(float)ReplayTicks),4,Lime);
            return;
        }
        if(match.State==Phase.Goal)
        {
            int scoring=match.ScoringTeam;
            Card(520,292,560,150,new Color("041222e0"),22);
            Rect(537,292,526,7,Kits[teams[scoring]]);
            Txt(match.OwnGoal?"OWN GOAL":"GOAL!",520,372,76,Lime,560,title);
            Txt($"{Names[match.Last].ToUpperInvariant()}   ·   {Short[teams[scoring]]}   {match.Teams[0].Goals} – {match.Teams[1].Goals}",520,418,24,Ice,560);
        }
        else if(match.State==Phase.Interval)
        {
            Card(560,300,480,120,new Color("041222d8"),22);
            Txt($"{match.IntervalTitle}   {match.Teams[0].Goals} – {match.Teams[1].Goals}",560,376,42,Ice,480,title);
        }
        PlayerPill(0,40);
        PlayerPill(1,1200);
        Card(651,701,298,177,new Color("041222a0"),16);
        Rect(667,715,266,149,new Color("1f6a3a55"));
        Field(new(667,715,266,149),new Color("d8efe8a8"));
        V Radar(System.Numerics.Vector2 p) => new(800+p.X*266/105,789.5f-p.Y*149/68);
        foreach(var p in match.Players)
        {
            if(p.SentOff)continue;
            var pos=Radar(p.P);
            if(p.Id==match.Selected[p.Team]) Dot(pos,7,Ice);
            Dot(pos,5.6f,Ink);
            Dot(pos,4.4f,Kits[teams[p.Team]]);
        }
        var ballPos=Radar(match.Ball.P);
        Dot(ballPos,5.5f,Ink);
        Dot(ballPos,4,Lime);
    }

    private void PlayerPill(int t,int x)
    {
        int id=match.Selected[t];
        var player=match.Players[id];
        Card(x,769,360,88,Glass,22);
        Crest(teams[t],new(x+42,813),.48f);
        Txt($"{id%11+1:00}    {Names[id].ToUpperInvariant()}",x+83,809,23,Ice,0,title);
        Rect(x+83,824,188,7,Stroke);
        Rect(x+83,824,188*player.Stamina,7,player.Stamina>.3f?Lime:new Color("ff7656"));
        float power=t==0 ? home.Power : local ? away.Power : 0;
        V center=new(x+314,813);
        for(int i=0;i<12;i++)
        {
            float angle=2.37f+i*.39f;
            overlay.DrawArc(center,27,angle,angle+.31f,8,i<power*12 ? Lime : new Color("466078"),5,true);
        }
        if(player.Bookings>0)Rect(x+260,786,12,18,new Color("ffd632"));
        Txt(t==0?"P1":local?"P2":"AI",x+285,820,16,Ice,58);
    }
}
