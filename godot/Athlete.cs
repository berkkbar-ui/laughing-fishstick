using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

internal readonly record struct BodyFrame(Vector3 Position, float Heading, float Speed,
    float Stride, float Lean, float Pitch, float Shield, bool Carry, bool Rushing,
    Touch Contact, float Age, float Windup, float Dive, bool Keeper, bool Slide,
    float Gaze, float Reach, float Cheer, bool Sad, float Altitude, float Fall=0,
    int Foot=1, float Duration=.2f, Vector3 Target=default, int Hands=0, float Grip=0,
    int TouchFoot=0, float Tap=1, int TouchKind=0, Vector3 Dribble=default);

// Blender action sampler and contact solver for the skinned Blender rig.
// Axes: forward is -Z, right is +X. A positive X rotation swings a hanging limb forward.
// Render() is the only writer of every joint.
internal sealed class Athlete
{
    private const float Thigh = .43f, Shin = .42f, HipY = -.04f, HipX = .095f, Ankle = .07f;
    private static readonly Color[] Skin = [new("f1c9a5"), new("d9a47c"), new("a86f4c"), new("6f4430")];
    private static readonly Color[] Hair = [new("1c1612"), new("4a3220"), new("a8794a"), new("d9c08a")];
    private static readonly Dictionary<(string, Color), StandardMaterial3D> Materials = new();
    private readonly Skeleton3D skeleton;
    private readonly List<(int index, Node3D joint, Basis rest)> boneList=new();
    private (int index, Node3D joint, Basis rest)[] bones = [];
    private string[][] slots = [];
    private readonly Node3D body, hips, spine, neck, head;
    private readonly Node3D[] shoulder = new Node3D[2], elbow = new Node3D[2];
    private readonly Node3D[] hip = new Node3D[2], knee = new Node3D[2], ankle = new Node3D[2];
    private readonly List<MeshInstance3D> parts = new();
    private readonly MeshInstance3D ring, nextRing, chevron;
    private readonly Label3D number;
    private readonly int id;
    private readonly Node3D[,] fingers=new Node3D[2,5];
    private readonly Node3D[] wrist=new Node3D[2], toe=new Node3D[2];
    private readonly Node3D ribs, ribcage, jaw;
    private readonly Node3D[] clav=new Node3D[2], biceps=new Node3D[2], twist=new Node3D[2], quad=new Node3D[2], calf=new Node3D[2];
    private Touch action;
    private int foot=1;
    private float duration;
    private Vector3 contact, touchPoint;
    private int actionTick = -1000;
    private bool sliding;
    private readonly Vector3[] support=new Vector3[2];
    private readonly bool[] planting=new bool[2];
    private float dive, altitude, heading, lastTime = -1;

    public Athlete(Node3D parent, int team, int id)
    {
        this.id = id;

        body = new Node3D();
        parent.AddChild(body);
        hips = Pivot(body, 0, .95f, 0);
        spine = Pivot(hips, 0, 0, 0);
        ribs = Pivot(spine, 0, .19f, 0);
        ribcage = Pivot(ribs, 0, .13f, 0);
        neck = Pivot(ribcage, 0, .16f, 0);
        head = Pivot(neck, 0, .10f, 0);
        jaw = Pivot(head, 0, .05f, .02f);
        var style=id%11==0?4:(id*3+id/4)%4;
        var model=GD.Load<PackedScene>("res://models/Footballer"+(style==0?"":style.ToString())+".glb").Instantiate<Node3D>();
        body.AddChild(model);
        skeleton=(Skeleton3D)model.FindChildren("*","Skeleton3D",true,false)[0];
        foreach(MeshInstance3D part in model.FindChildren("*","MeshInstance3D",true,false))parts.Add(part);
        number = new Label3D
        {
            Text = (id % 11 + 1).ToString(), FontSize = 96, PixelSize = .0026f, OutlineSize = 10, Shaded = false,
            Position = new(0, .21f, .118f), AlphaCut = Label3D.AlphaCutMode.Discard,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        spine.AddChild(number);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            clav[i] = Pivot(ribcage, side * .075f, .09f, 0);
            shoulder[i] = Pivot(clav[i], side * .133f, -.005f, 0);
            biceps[i] = Pivot(shoulder[i], side * .016f, -.175f, 0);
            elbow[i] = Pivot(shoulder[i], 0, -.30f, 0);
            twist[i] = Pivot(elbow[i], side * .022f, -.155f, 0);
            hip[i] = Pivot(hips, side * HipX, HipY, 0);
            quad[i] = Pivot(hip[i], 0, -.19f, 0);
            knee[i] = Pivot(hip[i], 0, -Thigh, 0);
            calf[i] = Pivot(knee[i], 0, -.20f, 0);
            ankle[i] = Pivot(knee[i], 0, -Shin, 0);
        }
        void Bind(string name,Node3D joint){
            int index=skeleton.FindBone(name);
            if(index<0)throw new InvalidOperationException(name);
            boneList.Add((index,joint,skeleton.GetBoneGlobalRest(index).Basis.Orthonormalized()));
        }
        Bind("Hips",hips); Bind("Spine",spine); Bind("Ribs",ribs); Bind("Chest",ribcage);
        Bind("Neck",neck); Bind("Head",head); Bind("Jaw",jaw);
        for(int j=0;j<2;j++){
            wrist[j]=Pivot(elbow[j],(2*j-1)*.027f,-.272f,-.018f);
            toe[j]=Pivot(ankle[j],0,-.034f,-.116f);
            for(int f=0;f<5;f++){
                fingers[j,f]=Pivot(wrist[j],0,0,0);
                Bind("Finger"+j+f,fingers[j,f]);
            }
            Bind("Hand"+j,wrist[j]);Bind("Toe"+j,toe[j]);
            Bind("Clav"+j,clav[j]);Bind("Arm"+j,shoulder[j]);Bind("Biceps"+j,biceps[j]);
            Bind("Fore"+j,elbow[j]);Bind("Twist"+j,twist[j]);
            Bind("Thigh"+j,hip[j]);Bind("Quad"+j,quad[j]);Bind("Leg"+j,knee[j]);Bind("Calf"+j,calf[j]);Bind("Foot"+j,ankle[j]);
        }
        spine.AddChild(new Label3D{Text=KickOff.Names[id].ToUpperInvariant(),Position=new(0,.337f,.12f),FontSize=48,PixelSize=.00093f,OutlineSize=8,AlphaCut=Label3D.AlphaCutMode.Discard});
        string color = team == 0 ? "dcff46" : "ff68c4";
        ring = Ring(parent, color, .54f);
        nextRing = Ring(parent, color, .5f, .035f);
        chevron = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = .22f, BottomRadius = 0, Height = .38f, RadialSegments = 4, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false
        };
        parent.AddChild(chevron);
        bones = boneList.ToArray();
        slots = new string[parts.Count][];
        for (int p = 0; p < parts.Count; p++)
        {
            var mesh = parts[p].Mesh;
            slots[p] = new string[mesh.GetSurfaceCount()];
            for (int s = 0; s < slots[p].Length; s++)
            {
                string name = mesh.SurfaceGetMaterial(s).ResourceName;
                int dot = name.IndexOf('.');
                slots[p][s] = dot < 0 ? name : name[..dot];
            }
        }
    }

    private static Node3D Pivot(Node3D parent, float x, float y, float z)
    {
        var node = new Node3D { Position = new(x, y, z) };
        parent.AddChild(node);
        return node;
    }

    public static MeshInstance3D Ring(Node3D parent, string color, float radius, float width = .085f)
    {
        var result = new MeshInstance3D
        {
            Mesh = new TorusMesh { OuterRadius = radius, InnerRadius = radius - width, Rings = 48, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false
        };
        parent.AddChild(result);
        return result;
    }

    private static readonly Shader ClothShader = GD.Load<Shader>("res://shaders/cloth.gdshader");
    private static readonly Dictionary<(Color, Color, int), ShaderMaterial> Cloths = new();

    private static ShaderMaterial Cloth(Color baseColor, Color accent, int pattern)
    {
        if (!Cloths.TryGetValue((baseColor, accent, pattern), out var m))
        {
            m = new ShaderMaterial { Shader = ClothShader };
            m.SetShaderParameter("base_color", baseColor);
            m.SetShaderParameter("accent_color", accent);
            m.SetShaderParameter("pattern", pattern);
            Cloths[(baseColor, accent, pattern)] = m;
        }
        return m;
    }

    private static StandardMaterial3D Material(string slot, Color color)
    {
        if (!Materials.TryGetValue((slot, color), out var m))
            Materials[(slot, color)] = m = new StandardMaterial3D
            {
                AlbedoColor = color, Roughness = slot is "Boots" ? .28f : slot == "Glove" ? .36f : slot == "Skin" ? .48f : slot == "Hair" ? .52f : .74f,
                SubsurfScatterEnabled = slot == "Skin", SubsurfScatterStrength = .42f,
                RimEnabled = slot is "Skin" or "Hair", Rim = .32f, RimTint = .68f,
                Metallic = slot is "Boots" ? .12f : 0,
                ClearcoatEnabled = slot == "Boots", Clearcoat = .35f, ClearcoatRoughness = .22f
            };
        return m;
    }

    public void Kit(Color shirt, Color shorts, bool keeper, int pattern = 0)
    {
        actionTick = -1000;
        lastTime=-1;
        action=Touch.None;
        Array.Clear(planting);
        sliding = false;
        var skin = Skin[(id * 7 + 3) % Skin.Length];
        var hairColor = Hair[(id * 3 + id/5) % Hair.Length];
        // Reusable body presets: height and build vary per player.
        float tall = .96f + (id * 13 % 9) * .0125f, build = .94f + (id * 7 % 8) * .02f;
        body.Scale = new Vector3(build, tall, build);
        var sock = keeper ? shorts : shirt.Darkened(.12f);
        bool lightShirt = shirt.Luminance > .5f;
        number.Modulate = lightShirt ? new Color("0b1220") : Colors.White;
        number.OutlineModulate = lightShirt ? Colors.White : new Color("0b1220");
        for (int p = 0; p < parts.Count; p++)
            for (int s = 0; s < slots[p].Length; s++)
            {
                string slot = slots[p][s];
                parts[p].SetSurfaceOverrideMaterial(s, slot switch
                {
                    "Shirt" => keeper ? Cloth(shirt, shirt.Darkened(.2f), 0) : Cloth(shirt, shirt.Luminance > .6f ? shirt.Darkened(.14f) : shirt.Lightened(.12f), pattern),
                    "Shorts" => Material(slot, shorts),
                    "Socks" => Material(slot, sock),
                    "Glove" => Material(slot,new Color("edf0dd")),
                    "Gold" => Material(slot,new Color("ffba45")),
                    "Lip" => Material(slot,skin.Lerp(new Color("762d2d"),.55f)),
                    "Hair" => Material(slot, hairColor),
                    "Collar" => Material(slot, shorts),
                    "White" => Material(slot,Colors.White),
                    "Eye" => Material(slot, new Color("120c0a")),
                    "Boots" => Material(slot, new Color(keeper ? "e8f23c" : "15181d")),
                    "Hand" => keeper ? Material("Glove", Colors.White.Darkened(.05f)) : Material("Skin", skin),
                    _ => Material("Skin", skin)
                });
            }
    }

    public BodyFrame Capture(Player p, Match match, float windup, float cheer, bool sad, ContactEvent? hit)
    {
        // A tackle attempt comes from the simulation; a committed run-in becomes a slide, a stab otherwise.
        if (p.TackleTick == match.Tick && match.Tick - actionTick > 54)
        {
            foot=p.LungeFoot;
            action = Touch.Tackle;
            actionTick = match.Tick;
            sliding = p.Slide > 0;
        }
        if (p.Keeper && p.DiveTick == match.Tick)
        {
            action = Touch.Save;
            actionTick = match.Tick;
            sliding = false;
            dive = Side(p, p.P + p.Velocity) < 0 ? -1 : 1;
            altitude = Mathf.Clamp((match.Ball.H - .3f) / 1.5f, 0, 1);
        }
        if (p.LastAction == match.Tick && p.Contact is not Touch.Control)
        {
            bool underway = action == p.Contact && (action == Touch.Tackle || action == Touch.Save) && match.Tick - actionTick < 70;
            if (!underway)
            {
                sliding = false;
                action = p.Contact;
                actionTick = match.Tick;
            }
            if (action == Touch.Save)
            {
                dive = Side(p, match.Ball.P) < 0 ? -1 : 1;
                altitude = Mathf.Clamp((match.Ball.H - .3f) / 1.5f, 0, 1);
            }
        }
        if(p.TouchTick==match.Tick) touchPoint=new(match.Ball.P.X,match.Ball.H,-match.Ball.P.Y);
        if(hit is ContactEvent e && !e.Save){
            foot=Math.Clamp(e.Foot,0,1);
            contact=new(e.Ball.X,e.BallHeight,-e.Ball.Y);
        }
        var move=action;
        int origin=actionTick;
        if(p.Kicking(match.Tick) && match.Tick>=p.SwingStart && p.KickKind is not (Kick.Throw or Kick.Header)){
            move=p.KickKind is Kick.Shot or Kick.Volley or Kick.Clear or Kick.Punt ? Touch.Laces : Touch.Instep;
            origin=p.KickStrike;
            duration=Math.Max(1,origin-p.SwingStart)/120f;
            foot=p.KickFoot;
            var point=MathGame.ContactPoint(p.P,p.Face,foot,p.KickKind);
            contact=new(point.X,MathGame.R,-point.Y);
        }
        float grip=p.Keeper ? p.Holding ? 1 : 1-Ease(.015f,.17f,(match.Tick-p.SaveTick)/120f) : 0;
        var target=grip>0 ? p.Holding && match.Tick>p.SaveTick
            ? new Vector3(match.Ball.P.X,match.Ball.H,-match.Ball.P.Y) : new Vector3(p.SaveX,p.SaveH,-p.SaveY) : contact;
        var face = p.Face;
        float lean = p.Lean.X * face.Y - p.Lean.Y * face.X;
        float pitch = p.Lean.X * face.X + p.Lean.Y * face.Y;
        var toBall = match.Ball.P - p.P;
        float gaze = 0;
        if (p.Id != match.Carrier && toBall.LengthSquared() > .25f)
            gaze = Mathf.Clamp(Mathf.Atan2(face.X * toBall.Y - face.Y * toBall.X, face.X * toBall.X + face.Y * toBall.Y), -1.1f, 1.1f);
        return new BodyFrame(new(p.P.X, 0, -p.P.Y), Mathf.Atan2(-p.Face.X, p.Face.Y),
            match.State == Phase.Play ? p.Velocity.Length() : 0, p.Stride, lean, pitch,
            p.Shield, p.Id == match.Carrier, p.Rushing, move, (match.Tick - origin) / 120f, windup, dive,
            p.Keeper, sliding, gaze, p.Keeper ? Reach(p, match) : 0, cheer, sad, altitude, Envelope((match.Tick-p.FallTick)/120f,.24f,.94f),
            foot,duration,target,p.Holding?3:p.SaveHands,grip,p.TouchFoot,(match.Tick-p.TouchTick)/120f,p.TouchKind,touchPoint);
    }

    // Signed lateral offset (positive = the keeper's right) of a point in the keeper's frame.
    private static float Side(Player p, System.Numerics.Vector2 point) =>
        (point.X - p.P.X) * p.Face.Y - (point.Y - p.P.Y) * p.Face.X;

    // A keeper leans toward a fast shot that is heading at the goal; the dive itself is the Save touch.
    private static float Reach(Player p, Match match)
    {
        var b = match.Ball;
        var rel = b.P - p.P;
        float dist = rel.Length(), speed = b.Velocity.Length();
        if (speed < 9 || dist > 16 || dist < .5f || System.Numerics.Vector2.Dot(b.Velocity, -rel) < .6f * speed * dist)
            return 0;
        float forward = System.Numerics.Vector2.Dot(rel, p.Face);
        float travel = Math.Max(0, forward) / Math.Max(.1f, speed);
        float lateral = Side(p, b.P + b.Velocity * travel);
        return Mathf.Clamp(lateral / 2.4f, -1, 1) * Mathf.Clamp((16 - dist) / 9, 0, 1);
    }

    private static float Ease(float start, float end, float t)
    {
        float x = Mathf.Clamp((t - start) / (end - start), 0, 1);
        return x * x * (3 - 2 * x);
    }

    private static float Envelope(float age, float peak, float end) =>
        age < 0 ? 0 : Ease(0, peak, age) * (1 - Ease(peak, end, age));

    // Blender tracks are sampled in degrees, with the active side mirrored at playback.
    private static float Key(float[] clip,float phase,int channel){
        int end=clip.Length/7-1;
        float t=Mathf.Clamp(phase,0,1)*end;
        int i=Math.Min(end-1,(int)t);
        float u=t-i;u=u*u*(3-2*u);
        return Mathf.DegToRad(Mathf.Lerp(clip[i*7+channel],clip[i*7+channel+7],u));
    }

    // Solve in parent space to remove the player's non-uniform height and width scaling.
    private static void ReachIK(Node3D upper,Node3D lower,Vector3 target,float a,float b,Vector3 pole,float weight){
        var v=upper.GetParent<Node3D>().ToLocal(target)-upper.Position;
        float d=Mathf.Clamp(v.Length(),Mathf.Abs(a-b)+.001f,a+b-.0001f);
        var dir=v.Normalized();
        var plane=(pole-dir*dir.Dot(pole)).Normalized();
        if(dir.IsZeroApprox() || plane.IsZeroApprox()) return;
        float x=(a*a-b*b+d*d)/(2*d);
        var bend=dir*x+plane*Mathf.Sqrt(Mathf.Max(0,a*a-x*x));
        var q=new Quaternion(Vector3.Down,bend.Normalized());
        upper.Quaternion=upper.Quaternion.Slerp(q,weight);
        lower.Quaternion=lower.Quaternion.Slerp(q.Inverse()*new Quaternion(Vector3.Down,(dir*d-bend).Normalized()),weight);
    }

    // mark: 0 none, 1 controlled player (ring and chevron), 2 next player a switch would select.
    public void Render(BodyFrame p, float time, int mark)
    {
        body.Position = p.Position;
        // The simulation pivots its facing almost instantly; the rig turns at an athletic 10 rad/s.
        float dt = time - lastTime;
        lastTime = time;
        heading = dt <= 0 || dt > .1f ? p.Heading
            : heading + Mathf.Clamp(Mathf.AngleDifference(heading, p.Heading), -10 * dt, 10 * dt);
        body.Rotation = new(0, heading, 0);
        ring.Visible = mark == 1;
        chevron.Visible = mark == 1;
        nextRing.Visible = mark == 2;
        ring.Position = nextRing.Position = body.Position + Vector3.Up * .058f;
        chevron.Position = body.Position + Vector3.Up * (2.45f + .08f * Mathf.Sin(time * 5));

        float speed = p.Speed;
        float run = Mathf.Clamp(speed / 7.5f, 0, 1);
        float amp = Mathf.Clamp(.3f + speed * .1f, 0, .82f) * Ease(.25f, 1.3f, speed);
        float breathe = Mathf.Sin(2.6f * time + id * 1.7f);
        float lean = Mathf.Clamp(p.Lean, -.5f, .5f), fwd = Mathf.Clamp(p.Pitch, -.5f, .5f);

        // Event weights.
        // The visible lead-in (negative Age) is back-filled from the simulation's event a few ticks ahead.
        float age = p.Age, pre = age < 0 ? Ease(-.045f, 0, age) : 1;
        bool kicking = p.Contact is Touch.Instep or Touch.Laces;
        float progress=age<0 ? .6f*(1+age/Mathf.Max(.008f,p.Duration)) : .6f+.4f*age/.29f;
        float kick=kicking ? Ease(0,.17f,progress)*(1-Ease(.81f,1,progress)) : 0;
        float[] clip=p.Contact==Touch.Laces ? Moves.Drive : Moves.Pass;
        int lead=p.Foot, other=1-lead, sign=2*lead-1;
        bool lunge = p.Contact is Touch.Tackle or Touch.Block && !p.Slide;
        float stab = lunge ? pre * (1 - Ease(.2f, .42f, age)) : 0;
        float slide = p.Slide && p.Contact == Touch.Tackle ? pre * (1 - Ease(.25f, .46f, age)) : 0;
        float jump = p.Contact == Touch.Header ? pre * (age < 0 ? .3f : (.3f + .7f * Ease(0, .12f, age)) * (1 - Ease(.12f, .45f, age))) : 0;
        float chest = p.Contact == Touch.Chest ? pre * (1 - Ease(.1f, .4f, age)) : 0;
        float save = p.Contact == Touch.Save ? pre * (1 - Ease(.4f, .95f, age)) : 0;
        float cheer = p.Cheer >= 0 ? Ease(0, .25f, p.Cheer) : 0;
        float reach = Mathf.Abs(p.Reach);
        float dir = save > 0 ? p.Dive * save + p.Reach * (1 - save) : p.Reach;
        float dived = Mathf.Max(save, reach * .85f);
        float slump = p.Sad ? 1 : 0;

        // Locomotion: left leg at phase, right leg opposite; arms counter-swing their opposite leg.
        Span<float> thigh = stackalloc float[2]; Span<float> shin = stackalloc float[2]; Span<float> foot = stackalloc float[2];
        Span<float> arm = stackalloc float[2]; Span<float> armOut = stackalloc float[2]; Span<float> fore = stackalloc float[2];
        float stance = .06f + .04f * run + .1f * p.Shield + (p.Keeper ? .3f : 0);
        float baseKnee = .12f + (p.Keeper ? .4f : 0) + .12f * p.Shield;
        float swing = .87f * amp * (p.Carry ? .85f : 1);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            float phase = p.Stride + (i == 0 ? 0 : Mathf.Pi);
            float u = Mathf.PosMod(phase / Mathf.Tau, 1);
            float gait=Ease(.1f,1.4f,speed);
            float Cycle(int channel){
                float jog=Key(p.Carry?Moves.Carry:Moves.Jog,u,channel);
                float walk=Mathf.Lerp(Key(Moves.Walk,u,channel),jog,Ease(1,4,speed));
                return Mathf.Lerp(walk,Key(Moves.Sprint,u,channel),Ease(4.5f,8,speed));
            }
            thigh[i]=Mathf.Lerp(stance+baseKnee*.45f,Cycle(0),gait);
            shin[i]=Mathf.Lerp(baseKnee,Cycle(1),gait);
            foot[i]=Cycle(2)*gait;
            arm[i]=Mathf.Lerp(-.1f,Cycle(3),gait);
            armOut[i] = side * (.1f + .12f * run + .5f * p.Shield + (p.Rushing ? .2f : 0) + (p.Keeper ? .55f : 0) + .03f * breathe);
            fore[i]=Mathf.Lerp(.34f,Cycle(4),gait)+(p.Keeper?.48f:0);
            float braking=Ease(.08f,.45f,-fwd);
            shin[i]=Mathf.Lerp(shin[i],Key(Moves.Brake,.48f,1),braking*.55f);
            if(i==p.TouchFoot && p.Tap<.22f){
                float tap=Ease(-.042f,0,p.Tap)*(1-Ease(.045f,.22f,p.Tap));
                thigh[i]=Mathf.Lerp(thigh[i],Key(Moves.Receive,.42f+p.Tap*2,0),tap*(p.TouchKind==3?.9f:.58f));
            }
        }

        float hipsPitch = 0, hipsRoll = -lean * .6f, hipsYaw = 0;
        float spinePitch = -(.06f + .2f * run + (p.Carry ? .1f : 0) + (p.Keeper ? .25f : 0)) - fwd * .5f;
        float spineYaw = .12f * swing * Mathf.Sin(p.Stride), spineRoll = 0;
        hipsYaw = -spineYaw * .8f;
        float? pelvisY = null;
        float extra = 0;

        if (kick>0){
            thigh[lead]=Mathf.Lerp(thigh[lead],Key(clip,progress,0),kick);
            shin[lead]=Mathf.Lerp(shin[lead],Key(clip,progress,1),kick);
            foot[lead]=Mathf.Lerp(foot[lead],Key(clip,progress,2),kick);
            arm[lead]=Mathf.Lerp(arm[lead],Key(clip,progress,3),kick);
            fore[lead]=Mathf.Lerp(fore[lead],Key(clip,progress,4),kick);
            armOut[other]=Mathf.Lerp(armOut[other],-sign*.86f,kick);
            arm[other]=Mathf.Lerp(arm[other],.73f,kick);
            hipsRoll+=sign*kick*Key(clip,progress,6);
            hipsYaw+=sign*kick*Mathf.Lerp(-.23f,.34f,Ease(.24f,.78f,progress));
            spineYaw-=hipsYaw*.82f;
            spinePitch=Mathf.Lerp(spinePitch,Key(clip,progress,5),kick);
        }
        if(stab>0){
            float t=.18f+age*1.9f;
            thigh[lead]=Mathf.Lerp(thigh[lead],Key(Moves.Tackle,t,0),stab);
            shin[lead]=Mathf.Lerp(shin[lead],Key(Moves.Tackle,t,1),stab);
            spinePitch-=stab*.36f;
            armOut[other]-=sign*stab*.62f;
        }
        if (jump > 0)
        {
            extra += .38f * jump;
            for (int i = 0; i < 2; i++) { thigh[i] = Mathf.Lerp(thigh[i], .5f, jump); shin[i] = Mathf.Lerp(shin[i], .9f, jump); }
            spinePitch += Mathf.Lerp(.3f, -.4f, Ease(0, .15f, age)) * jump;
            for (int i = 0; i < 2; i++) { arm[i] = Mathf.Lerp(arm[i], 1.2f, jump); armOut[i] += (i == 0 ? -1 : 1) * .5f * jump; }
        }
        if (chest > 0)
        {
            spinePitch += .3f * chest;
            for (int i = 0; i < 2; i++) armOut[i] += (i == 0 ? -1 : 1) * .55f * chest;
        }
        if (slide > 0)
        {
            hipsPitch = 1.3f * slide;
            pelvisY = Mathf.Lerp(.93f, .34f, slide);
            thigh[lead] = Mathf.Lerp(thigh[lead], Key(Moves.Slide,age*2,0), slide); shin[lead] = Mathf.Lerp(shin[lead], .05f, slide);
            thigh[other] = Mathf.Lerp(thigh[other], .5f, slide); shin[other] = Mathf.Lerp(shin[other], 1.5f, slide);
            spinePitch += -.85f * slide;
            arm[0] = Mathf.Lerp(arm[0], -.3f, slide); armOut[0] = Mathf.Lerp(armOut[0], -1.1f, slide);
            arm[1] = Mathf.Lerp(arm[1], 2.2f, slide); armOut[1] = Mathf.Lerp(armOut[1], .3f, slide);
        }
        if (dived > 0)
        {
            // Directional dive: lateral roll toward the ball, arms fully extended overhead, legs trailing.
            float roll = -Mathf.Sign(dir) * (1.4f - .55f * p.Altitude) * dived * Mathf.Min(1, .35f + Mathf.Abs(dir));
            hipsRoll += roll;
            if (save > 0) pelvisY = Mathf.Lerp(.93f, .5f + .35f * p.Altitude, save);
            extra += .25f * p.Altitude * save;
            for (int i = 0; i < 2; i++)
            {
                arm[i] = Mathf.Lerp(arm[i], Key(Moves.Dive,.26f+age*.74f,3) + .15f*p.Altitude, dived); fore[i] = Mathf.Lerp(fore[i], .12f, dived);
                armOut[i] = Mathf.Lerp(armOut[i], (i == 0 ? -1 : 1) * .12f, dived);
                thigh[i] = Mathf.Lerp(thigh[i], -.25f - .2f * i, dived);
                shin[i] = Mathf.Lerp(shin[i], .5f + .5f * i, dived);
            }
            spinePitch = Mathf.Lerp(spinePitch, -.1f, dived);
        }
        if (cheer > 0)
        {
            float hop = Mathf.Abs(Mathf.Sin(p.Cheer * 9));
            extra += .13f * hop * cheer;
            spinePitch += .15f * cheer;
            for (int i = 0; i < 2; i++)
            {
                arm[i] = Mathf.Lerp(arm[i], Key(Moves.Celebrate,.4f+.32f*hop,3), cheer);
                armOut[i] = Mathf.Lerp(armOut[i], (i == 0 ? -1 : 1) * .45f, cheer);
                fore[i] = Mathf.Lerp(fore[i], .35f, cheer);
            }
        }
        if (slump > 0)
        {
            spinePitch -= .2f * slump;
            for (int i = 0; i < 2; i++) { arm[i] = Mathf.Lerp(arm[i], .1f, slump); fore[i] = Mathf.Lerp(fore[i], 1.2f, slump); armOut[i] += (i == 0 ? -1 : 1) * .35f * slump; }
        }

        float step=MathGame.StepLength(speed);
        float stanceTime=Mathf.Min(.47f,.278f/step);
        float y=.945f-.096f*Ease(.15f,3,speed)+.014f*run*Mathf.Cos(2*p.Stride+1.4f)
            -(p.Keeper?.056f:0)+.019f*kick;
        y=(pelvisY??y)+extra+.005f*breathe;
        hips.Position = new(-sign*.05f*kick, Mathf.Lerp(y,.26f,p.Fall), 0);
        hipsPitch=Mathf.Lerp(hipsPitch,-1.22f,p.Fall);
        hips.Rotation = new(hipsPitch, hipsYaw, hipsRoll);
        spine.Rotation = new(spinePitch, spineYaw, spineRoll + .02f * breathe);
        ribs.Rotation = new(spinePitch * .18f + .012f * breathe, spineYaw * .35f, spineRoll * .25f);
        ribcage.Rotation = new(spinePitch * .12f + .02f * breathe, spineYaw * .2f, 0);
        neck.Rotation = new(-spinePitch * .4f, p.Gaze * .35f, 0);
        head.Rotation = new(-spinePitch * .35f - (p.Sad ? .3f : 0), p.Gaze * .65f, 0);
        jaw.Rotation = new(.08f * cheer + .12f * jump + .04f * Mathf.Max(0, breathe), 0, 0);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            clav[i].Rotation = new(arm[i] * .08f, 0, side * (.05f + .1f * run) + hipsRoll * .15f);
            shoulder[i].Rotation = new(Mathf.Lerp(arm[i],Key(Moves.Fall,.5f,3),p.Fall), 0, armOut[i]);
            biceps[i].Rotation = new(shoulder[i].Rotation.X * .18f, 0, 0);
            elbow[i].Rotation = new(fore[i], 0, 0);
            twist[i].Rotation = new(0, side * fore[i] * .22f, 0);
            hip[i].Rotation = new(thigh[i], 0, side * .05f);
            quad[i].Rotation = new(thigh[i] * .12f, 0, 0);
            knee[i].Rotation = new(-shin[i], 0, 0);
            calf[i].Rotation = new(-shin[i] * .16f, 0, 0);
            ankle[i].Rotation = new(foot[i], 0, 0);
        }
        if(p.Grip>0){
            // Lean from the pelvis when a low or wide save lies beyond shoulder reach.
            int near=shoulder[0].GlobalPosition.DistanceSquaredTo(p.Target)<shoulder[1].GlobalPosition.DistanceSquaredTo(p.Target)?0:1;
            if(p.Hands==1)near=0;
            if(p.Hands==2)near=1;
            Vector3 d=p.Target-shoulder[near].GlobalPosition;
            if(d.Length()>.63f)hips.GlobalPosition+=d.Normalized()*Mathf.Min(.62f,d.Length()-.63f)*p.Grip;
        }
        for(int i=0;i<2;i++){
            int side=2*i-1;
            float u=Mathf.PosMod(p.Stride/Mathf.Tau+.5f*i,1);
            float phase=u>.88f?u-1:u;
            bool brace=kick>.01f && i==other;
            bool mobile=slide+save+jump+stab+p.Fall+cheer<.015f;
            bool walking=speed>.15f;
            float load=walking ? Ease(-.105f,0,phase)*(1-Ease(stanceTime,stanceTime+.11f,phase)) : 1;
            if(brace)load=Mathf.Max(load,kick);
            if(!mobile)load=0;
            if(i==lead)load*=1-kick;
            Vector3 desired=body.ToGlobal(new Vector3(side*HipX,Ankle,brace?-.13f:walking?step*(2*phase-stanceTime):0));
            if(load>0){
                if(!planting[i] || dt<0 || dt>.1f || desired.DistanceTo(support[i])>.32f)
                    support[i]=desired;
                desired=support[i];
            }
            planting[i]=load>0;
            if(mobile && walking && kick==0){
                // Interpolate the end effector, with toe-off clearance before recovery.
                var swingAt=ankle[i].GlobalPosition;
                swingAt.Y=Mathf.Max(.133f,swingAt.Y);
                desired=swingAt.Lerp(desired,load);
                float edge=Mathf.Max(-phase,phase-stanceTime);
                desired.Y=Mathf.Max(desired.Y,Ankle*body.Scale.Y+.058f*Ease(0,.053f,edge));
                load=1;
            }
            float hit=kick*(1-Ease(0,age<0?.07f:.055f,Mathf.Abs(age)));
            if(i==lead && hit>0){
                // Continue the swing through contact. The ball accelerates away independently.
                float arc=Mathf.Clamp(age,-.045f,.055f);
                var boot=p.Target+Forward.Normalized()*(arc*(clip==Moves.Drive?6.6f:4.8f)-.11f-.196f*body.Scale.Z);
                boot.Y+=Mathf.Max(0,arc)*1.65f-.025f;
                desired=desired.Lerp(boot,hit);
                load=Mathf.Max(load,hit);
            }else if(i==p.TouchFoot && mobile && kick==0 && p.Tap<.105f){
                float tap=Ease(-.042f,0,p.Tap)*(1-Ease(.005f,.105f,p.Tap));
                var point=p.Dribble-Forward.Normalized()*.293f-Vector3.Up*.024f;
                point.Y=Mathf.Max(point.Y,.098f);
                desired=desired.Lerp(point,tap);
                load=Mathf.Max(load,tap);
            }
            if(mobile && ankle[i].GlobalPosition.Y<Ankle && load<1){
                var raised=ankle[i].GlobalPosition;
                raised.Y=Ankle;
                desired=raised.Lerp(desired,load);
                load=1;
            }
            if(load>0){
                ReachIK(hip[i],knee[i],desired,Thigh,Shin,Vector3.Forward,load);
                var flat=(hips.Basis*hip[i].Basis*knee[i].Basis).Inverse().GetRotationQuaternion();
                ankle[i].Quaternion=ankle[i].Quaternion.Slerp(flat,load);
            }
            if(mobile && ankle[i].GlobalPosition.Y<Ankle-.001f){
                var ground=ankle[i].GlobalPosition;
                ground.Y=Ankle;
                ReachIK(hip[i],knee[i],ground,Thigh,Shin,Vector3.Forward,1);
                ankle[i].Basis=(hips.Basis*hip[i].Basis*knee[i].Basis).Inverse();
            }
            toe[i].Rotation=new(.24f*run*Envelope(phase-stanceTime,.055f,.15f),0,0);
            for(int f=0;f<5;f++)
                fingers[i,f].Rotation=new(0,0,-side*(f==4?.19f:p.Keeper?.12f+p.Grip*.44f:.38f+.095f*f+.2f*run));
            wrist[i].Rotation=new(.17f*(1-p.Grip),side*.35f,-side*.13f);
            if((p.Hands & (1<<i))!=0 && p.Grip>0)
                ReachIK(shoulder[i],elbow[i],p.Target+body.Basis.X*side*.08f,.30f,.355f,new Vector3(side,-1,.35f),p.Grip);
        }
        for(int b=0;b<bones.Length;b++){
            var (index,joint,rest)=bones[b];
            Basis local=skeleton.GetBoneRest(index).Basis.Orthonormalized()*rest.Inverse()*joint.Basis*rest;
            skeleton.SetBonePoseRotation(index,local.GetRotationQuaternion());
        }
        skeleton.SetBonePosePosition(bones[0].index,hips.Position);
    }

    // Positions used by the smoke test: world ankle heights and boot travel in the body's frame.
    public Vector3 Position => body.Position;
    // Joint readings for the gameplay scenarios.
    public float HipsY => hips.Position.Y;
    public float HipsPitch => hips.Rotation.X;
    public float HipsRoll => hips.Rotation.Z;
    public float ThighAngle(int leg) => hip[leg].Rotation.X;
    public Vector3 ToeAt(int leg)=>ankle[leg].ToGlobal(new Vector3(0,.023f,-.196f));
    public Vector3 AnkleAt(int leg) => ankle[leg].GlobalPosition;
    public float GloveGap(Vector3 target)=>Mathf.Min(
        elbow[0].ToGlobal(Vector3.Down*.355f).DistanceTo(target),
        elbow[1].ToGlobal(Vector3.Down*.355f).DistanceTo(target));
    public float HandHeight() => Mathf.Max(elbow[0].ToGlobal(new Vector3(0, -.38f, 0)).Y, elbow[1].ToGlobal(new Vector3(0, -.38f, 0)).Y);
    public Vector3 Forward => -body.GlobalTransform.Basis.Z;
    public float LowestAnkle() => Mathf.Min(ankle[0].GlobalPosition.Y, ankle[1].GlobalPosition.Y);
    public Vector3 BodyLocal(int leg) => body.ToLocal(ankle[leg].GlobalPosition);

}
