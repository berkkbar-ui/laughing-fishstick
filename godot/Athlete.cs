using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using Rg = (float t, float a, float b, float off, bool z);

internal readonly record struct BodyFrame(Vector3 Position, float Heading, float Speed,
    float Stride, float Lean, float Pitch, float Shield, bool Carry, bool Rushing,
    Touch Contact, float Age, float Windup, float Dive, bool Keeper, bool Slide,
    float Gaze, float Reach, float Cheer, bool Sad, float Altitude, float Fall=0);

// Procedural pose driver for the skinned Blender rig.
// Axes: forward is -Z, right is +X. A positive X rotation swings a hanging limb forward.
// Render() is the only writer of every joint.
internal sealed class Athlete
{
    private const float Thigh = .43f, Shin = .42f, HipY = -.04f, HipX = .095f, Ankle = .07f;
    private static readonly Color[] Skin = [new("f1c9a5"), new("d9a47c"), new("a86f4c"), new("6f4430")];
    private static readonly Color[] Hair = [new("1c1612"), new("4a3220"), new("a8794a"), new("d9c08a")];
    private static readonly Dictionary<(string, Color), StandardMaterial3D> Materials = new();
    private readonly Skeleton3D skeleton;
    private readonly List<(int index, Node3D joint, Basis rest)> bones=new();
    private readonly Node3D body, hips, spine, neck, head;
    private readonly Node3D[] shoulder = new Node3D[2], elbow = new Node3D[2];
    private readonly Node3D[] hip = new Node3D[2], knee = new Node3D[2], ankle = new Node3D[2];
    private readonly List<MeshInstance3D> parts = new();
    private readonly List<MeshInstance3D> hair = new();
    private readonly MeshInstance3D ring, nextRing, chevron;
    private readonly Label3D number;
    private readonly int id;
    private Touch action;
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
        neck = Pivot(spine, 0, .48f, 0);
        head = Pivot(neck, 0, .10f, 0);
        var style=(id*3+id/4)%4;
        var model=GD.Load<PackedScene>("res://models/Footballer"+(style==0?"":style.ToString())+".glb").Instantiate<Node3D>();
        body.AddChild(model);
        skeleton=(Skeleton3D)model.FindChildren("*","Skeleton3D",true,false)[0];
        foreach(MeshInstance3D part in model.FindChildren("*","MeshInstance3D",true,false))parts.Add(part);
        number = new Label3D
        {
            Text = (id % 11 + 1).ToString(), FontSize = 96, PixelSize = .0026f, OutlineSize = 10, Shaded = false,
            Position = new(0, .21f, .127f), AlphaCut = Label3D.AlphaCutMode.Discard,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        spine.AddChild(number);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            shoulder[i] = Pivot(spine, side * .208f, .415f, 0);
                elbow[i] = Pivot(shoulder[i], 0, -.30f, 0);
                hip[i] = Pivot(hips, side * HipX, HipY, 0);
                knee[i] = Pivot(hip[i], 0, -Thigh, 0);
                ankle[i] = Pivot(knee[i], 0, -Shin, 0);
            }
        void Bind(string name,Node3D joint){
            int index=skeleton.FindBone(name);
            if(index<0)throw new InvalidOperationException(name);
            bones.Add((index,joint,skeleton.GetBoneGlobalRest(index).Basis.Orthonormalized()));
        }
        Bind("Hips",hips); Bind("Spine",spine);Bind("Neck",neck);Bind("Head",head);
        for(int j=0;j<2;j++){
            Bind("Arm"+j,shoulder[j]);Bind("Fore"+j,elbow[j]);Bind("Thigh"+j,hip[j]);Bind("Leg"+j,knee[j]);Bind("Foot"+j,ankle[j]);
        }
        spine.AddChild(new Label3D{Text=KickOff.Names[id].ToUpperInvariant(),Position=new(0,.337f,.124f),FontSize=48,PixelSize=.00093f,OutlineSize=8,AlphaCut=Label3D.AlphaCutMode.Discard});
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
                AlbedoColor = color, Roughness = slot is "Boots" or "Glove" ? .4f : slot == "Skin" ? .55f : slot == "Hair" ? .6f : .82f,
                SubsurfScatterEnabled = slot == "Skin", SubsurfScatterStrength = .3f,
                RimEnabled = slot == "Skin", Rim = .25f, RimTint = .6f,
                Metallic = slot is "Boots" ? .05f : 0
            };
        return m;
    }

    public void Kit(Color shirt, Color shorts, bool keeper, int pattern = 0)
    {
        actionTick = -1000;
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
        foreach (var part in parts)
            for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++)
            {
                string slot = part.Mesh.SurfaceGetMaterial(s).ResourceName.Split('.')[0];
                part.SetSurfaceOverrideMaterial(s, slot switch
                {
                    "Shirt" => keeper ? Cloth(shirt, shirt.Darkened(.2f), 0) : Cloth(shirt, shirt.Luminance > .6f ? shirt.Darkened(.14f) : shirt.Lightened(.12f), pattern),
                    "Sleeve" => Cloth(shirt, shirt, 0),
                    "Shorts" => Material(slot, shorts),
                    "Socks" => Material(slot, sock),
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

    public BodyFrame Capture(Player p, Match match, float windup, float cheer, bool sad)
    {
        // A tackle attempt comes from the simulation; a committed run-in becomes a slide, a stab otherwise.
        if (p.TackleTick == match.Tick && match.Tick - actionTick > 54)
        {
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
        var face = p.Face;
        float lean = p.Lean.X * face.Y - p.Lean.Y * face.X;
        float pitch = p.Lean.X * face.X + p.Lean.Y * face.Y;
        var toBall = match.Ball.P - p.P;
        float gaze = 0;
        if (p.Id != match.Carrier && toBall.LengthSquared() > .25f)
            gaze = Mathf.Clamp(Mathf.Atan2(face.X * toBall.Y - face.Y * toBall.X, face.X * toBall.X + face.Y * toBall.Y), -1.1f, 1.1f);
        return new BodyFrame(new(p.P.X, 0, -p.P.Y), Mathf.Atan2(-p.Face.X, p.Face.Y),
            match.State == Phase.Play ? p.Velocity.Length() : 0, p.Stride, lean, pitch,
            p.Shield, p.Id == match.Carrier, p.Rushing, action, (match.Tick - actionTick) / 120f, windup, dive,
            p.Keeper, sliding, gaze, p.Keeper ? Reach(p, match) : 0, cheer, sad, altitude, Envelope((match.Tick-p.FallTick)/120f,.24f,.94f));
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
        float power = p.Contact == Touch.Laces ? 1 : .7f;
        float strike = kicking ? (age < 0 ? Ease(-.045f, -.022f, age) : 1 - Ease(.16f, .55f, age)) : 0;
        float sweep = age < 0 ? Ease(-.022f, 0, age) : 1;
        float follow = kicking && age >= 0 ? Ease(0, .14f, age) : 0;
        float back = age > .3f || kicking ? 0 : Mathf.Clamp(p.Windup / .6f, 0, 1);
        float kick = Mathf.Max(strike, back);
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
            // The stance leg sweeps back at constant speed (matching ground speed, so the boot does not skate);
            // the swing leg recovers with a smooth, knee-bent arc.
            float wave = u < .5f ? 1 - 4 * u : -1 + 2 * Ease(0, 1, (u - .5f) * 2);
            float bell = u < .5f ? 0 : Mathf.Sin((u - .5f) * Mathf.Tau);
            float load = u < .5f ? Mathf.Sin(u * Mathf.Tau * 2) : 0;
            thigh[i] = stance + swing * wave + (p.Carry ? .1f * bell * run : 0);
            shin[i] = baseKnee + (.2f + 1.25f * run * swing / .82f) * Mathf.Pow(bell, 1.2f) * Ease(.25f, 1.3f, speed)
                      + .16f * run * load;
            float armSwing = -swing * (.51f + .62f * run) * Mathf.Cos(phase);
            arm[i] = armSwing - .05f;
            armOut[i] = side * (.1f + .12f * run + .5f * p.Shield + (p.Rushing ? .2f : 0) + (p.Keeper ? .55f : 0) + .03f * breathe);
            fore[i] = .35f + .9f * run + (p.Keeper ? .5f : 0) + .12f * Mathf.Max(0, armSwing);
        }

        float hipsPitch = 0, hipsRoll = -lean * .6f, hipsYaw = 0;
        float spinePitch = -(.06f + .2f * run + (p.Carry ? .1f : 0) + (p.Keeper ? .25f : 0)) - fwd * .5f;
        float spineYaw = .12f * swing * Mathf.Sin(p.Stride), spineRoll = 0;
        hipsYaw = -spineYaw * .8f;
        float? pelvisY = null;
        float extra = 0;

        // Kick: right leg is the kicker, left leg plants.
        if (kick > 0)
        {
            float strikeThigh = Mathf.Lerp(.75f + .45f * power, 1.2f + .5f * power, follow);
            float strikeKnee = Mathf.Lerp(.45f - .2f * power, .08f, follow);
            float kb = kicking ? 1 : back;
            float kThigh = Mathf.Lerp(-.25f - .45f * kb, strikeThigh, kicking ? sweep : 0);
            float kKnee = Mathf.Lerp(.5f + .95f * kb, strikeKnee, kicking ? sweep : 0);
            thigh[1] = Mathf.Lerp(thigh[1], kThigh, kick);
            shin[1] = Mathf.Lerp(shin[1], kKnee, kick);
            thigh[0] = Mathf.Lerp(thigh[0], -.04f, kick);
            shin[0] = Mathf.Lerp(shin[0], .3f, kick);
            hipsYaw += kick * (kicking ? Mathf.Lerp(-.2f, .35f * power, sweep) : -.2f * back);
            spineYaw -= kick * (kicking ? Mathf.Lerp(-.15f, .3f * power, sweep) : -.15f * back);
            spinePitch += strike * sweep * .18f * power;
            arm[0] = Mathf.Lerp(arm[0], .9f, kick); armOut[0] = Mathf.Lerp(armOut[0], -.7f, kick);
            arm[1] = Mathf.Lerp(arm[1], -.55f, kick); armOut[1] = Mathf.Lerp(armOut[1], .45f, kick);
        }
        if (stab > 0)
        {
            thigh[1] = Mathf.Lerp(thigh[1], 1.3f, stab); shin[1] = Mathf.Lerp(shin[1], .1f, stab);
            thigh[0] = Mathf.Lerp(thigh[0], .5f, stab); shin[0] = Mathf.Lerp(shin[0], .85f, stab);
            spinePitch -= .4f * stab;
            for (int i = 0; i < 2; i++) armOut[i] += (i == 0 ? -1 : 1) * .6f * stab;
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
            pelvisY = Mathf.Lerp(-1, .34f, slide);
            thigh[1] = Mathf.Lerp(thigh[1], .05f, slide); shin[1] = Mathf.Lerp(shin[1], .05f, slide);
            thigh[0] = Mathf.Lerp(thigh[0], .5f, slide); shin[0] = Mathf.Lerp(shin[0], 1.5f, slide);
            spinePitch += -.85f * slide;
            arm[0] = Mathf.Lerp(arm[0], -.3f, slide); armOut[0] = Mathf.Lerp(armOut[0], -1.1f, slide);
            arm[1] = Mathf.Lerp(arm[1], 2.2f, slide); armOut[1] = Mathf.Lerp(armOut[1], .3f, slide);
        }
        if (dived > 0)
        {
            // Directional dive: lateral roll toward the ball, arms fully extended overhead, legs trailing.
            float roll = -Mathf.Sign(dir) * (1.4f - .55f * p.Altitude) * dived * Mathf.Min(1, .35f + Mathf.Abs(dir));
            hipsRoll += roll;
            if (save > 0) pelvisY = Mathf.Lerp(-1, .5f + .35f * p.Altitude, save);
            extra += .25f * p.Altitude * save;
            for (int i = 0; i < 2; i++)
            {
                arm[i] = Mathf.Lerp(arm[i], 2.5f + .5f * p.Altitude, dived); fore[i] = Mathf.Lerp(fore[i], .12f, dived);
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
                arm[i] = Mathf.Lerp(arm[i], 2.7f + .25f * Mathf.Sin(p.Cheer * 9 + i * Mathf.Pi), cheer);
                armOut[i] = Mathf.Lerp(armOut[i], (i == 0 ? -1 : 1) * .45f, cheer);
                fore[i] = Mathf.Lerp(fore[i], .35f, cheer);
            }
        }
        if (slump > 0)
        {
            spinePitch -= .2f * slump;
            for (int i = 0; i < 2; i++) { arm[i] = Mathf.Lerp(arm[i], .1f, slump); fore[i] = Mathf.Lerp(fore[i], 1.2f, slump); armOut[i] += (i == 0 ? -1 : 1) * .35f * slump; }
        }

        // Lock stance in world space. Solve the sagittal two-link chain, blending through toe off.
        for(int leg=0;leg<2;leg++){
            float u=Mathf.PosMod(p.Stride/Mathf.Tau+.5f*leg,1);
            bool onGround=u<.5f && p.Speed>1 && kick+slide+save+jump+stab+p.Fall<.015f && dt>0 && dt<.09f;
            if(onGround){
                if(!planting[leg]){
                    float z=-Mathf.Min(.66f,p.Speed*Mathf.Pi*.5f/Mathf.Max(1,Mathf.Min(18,p.Speed*2.6f)));
                    support[leg]=body.ToGlobal(new Vector3(leg==0?-HipX:HipX,Ankle,z));
                }
                float forward=Mathf.Clamp(-body.ToLocal(support[leg]).Z,-.67f,.67f);
                float down=Mathf.Sqrt(Mathf.Max(.15f,.84f*.84f-forward*forward));
                float bend=Mathf.Acos(Mathf.Clamp((forward*forward+down*down-Thigh*Thigh-Shin*Shin)/(2*Thigh*Shin),-.9f,.999f));
                float a=Mathf.Atan2(forward,down)+Mathf.Atan2(Shin*Mathf.Sin(bend),Thigh+Shin*Mathf.Cos(bend));
                float weight=.95f*Ease(0,.035f,u)*(1-Ease(.445f,.5f,u));
                thigh[leg]=Mathf.Lerp(thigh[leg],a,weight);
                shin[leg]=Mathf.Lerp(shin[leg],bend,weight);
            }
            planting[leg]=onGround;
        }
        // Ankles keep the sole flat while planted and relaxed in flight.
        for (int i = 0; i < 2; i++)
        {
            float planted = 1 - Mathf.Clamp(shin[i] * 1.2f, 0, 1);
            foot[i] = -(thigh[i] - shin[i]) * (.35f + .65f * planted) - hipsPitch * planted;
        }
        foot[1] += kick * (kicking ? Mathf.Lerp(.3f, -.45f, sweep) : .3f);

        // Ground the lowest ankle on the pitch so feet never float or sink; running bounce falls out of this.
        float y = pelvisY ?? Ankle - Mathf.Min(AnkleHeight(thigh[0], shin[0]), AnkleHeight(thigh[1], shin[1]));
        if (pelvisY == null) y += extra + .006f * breathe;
        else if (save > 0 || slide > 0) y = Mathf.Lerp(Ankle - Mathf.Min(AnkleHeight(thigh[0], shin[0]), AnkleHeight(thigh[1], shin[1])), y,
            Mathf.Max(save, slide));
        hips.Position = new(0, Mathf.Lerp(y,.26f,p.Fall), 0);
        hipsPitch=Mathf.Lerp(hipsPitch,-1.22f,p.Fall);
        hips.Rotation = new(hipsPitch, hipsYaw, hipsRoll);
        spine.Rotation = new(spinePitch, spineYaw, spineRoll + .02f * breathe);
        neck.Rotation = new(-spinePitch * .4f + .03f * breathe * 0, p.Gaze * .35f, 0);
        head.Rotation = new(-spinePitch * .35f - (p.Sad ? .3f : 0), p.Gaze * .65f, 0);
        for (int i = 0; i < 2; i++)
        {
            shoulder[i].Rotation = new(arm[i], 0, armOut[i]);
            elbow[i].Rotation = new(fore[i], 0, 0);
            hip[i].Rotation = new(thigh[i], 0, (i == 0 ? -1 : 1) * .05f);
            knee[i].Rotation = new(-shin[i], 0, 0);
            ankle[i].Rotation = new(foot[i], 0, 0);
        }
        foreach(var (index,joint,rest) in bones){
            Basis local=skeleton.GetBoneRest(index).Basis.Orthonormalized()*rest.Inverse()*joint.Basis*rest;
            skeleton.SetBonePoseRotation(index,local.GetRotationQuaternion());
        }
        skeleton.SetBonePosePosition(bones[0].index,hips.Position);
    }

    // Ankle height relative to the pelvis origin for a thigh angle and knee flexion (rad).
    private static float AnkleHeight(float thigh, float flex) =>
        HipY - Thigh * Mathf.Cos(thigh) - Shin * Mathf.Cos(thigh - flex);

    // Positions used by the smoke test: world ankle heights and boot travel in the body's frame.
    public Vector3 Position => body.Position;
    // Joint readings for the gameplay scenarios.
    public float HipsY => hips.Position.Y;
    public float HipsPitch => hips.Rotation.X;
    public float HipsRoll => hips.Rotation.Z;
    public float ThighAngle(int leg) => hip[leg].Rotation.X;
    public Vector3 AnkleAt(int leg) => ankle[leg].GlobalPosition;
    public float HandHeight() => Mathf.Max(elbow[0].ToGlobal(new Vector3(0, -.38f, 0)).Y, elbow[1].ToGlobal(new Vector3(0, -.38f, 0)).Y);
    public Vector3 Forward => -body.GlobalTransform.Basis.Z;
    public float LowestAnkle() => Mathf.Min(ankle[0].GlobalPosition.Y, ankle[1].GlobalPosition.Y);
    public Vector3 BootLocal() => body.ToLocal(ankle[1].GlobalPosition);

}
