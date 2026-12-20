using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using Rg = (float t, float a, float b, float off, bool z);

internal readonly record struct BodyFrame(Vector3 Position, float Heading, float Speed,
    float Stride, float Lean, float Pitch, float Shield, bool Carry, bool Rushing,
    Touch Contact, float Age, float Windup, float Dive, bool Keeper, bool Slide,
    float Gaze, float Reach, float Cheer, bool Sad, float Altitude);

// One articulated 1.80 m footballer built from Node3D joint pivots and shared tapered meshes.
// Axes: forward is -Z, right is +X. A positive X rotation swings a hanging limb forward.
// Render() is the only writer of every joint.
internal sealed class Athlete
{
    private const float Thigh = .43f, Shin = .42f, HipY = -.04f, HipX = .095f, Ankle = .07f;
    private static readonly Color[] Skin = [new("f1c9a5"), new("d9a47c"), new("a86f4c"), new("6f4430")];
    private static readonly Color[] Hair = [new("1c1612"), new("4a3220"), new("a8794a"), new("d9c08a")];
    private static readonly Dictionary<(string, Color), StandardMaterial3D> Materials = new();
    private static ArrayMesh[] hairMeshes = null!;
    private static ArrayMesh? faceBit, earBit, eyeBit, pelvisMesh, torsoMesh, neckMesh, headMesh, armMesh, foreMesh, thighMesh, shinMesh, bootMesh;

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
    private float dive, altitude, heading, lastTime = -1;

    public Athlete(Node3D parent, int team, int id)
    {
        this.id = id;
        BuildMeshes();
        body = new Node3D();
        parent.AddChild(body);
        hips = Pivot(body, 0, .95f, 0);
        Part(hips, pelvisMesh!);
        spine = Pivot(hips, 0, 0, 0);
        Part(spine, torsoMesh!);
        neck = Pivot(spine, 0, .48f, 0);
        Part(neck, neckMesh!);
        head = Pivot(neck, 0, .10f, 0);
        Part(head, headMesh!);
        foreach (var hairStyle in hairMeshes) hair.Add(Part(head, hairStyle));
        Part(head, faceBit!, new Vector3(0, .105f, -.104f), new Vector3(-Mathf.Pi / 2 + .25f, 0, 0));
        for (int e = -1; e <= 1; e += 2) Part(head, earBit!, new Vector3(e * .092f, .13f, .01f), new Vector3(0, 0, -e * Mathf.Pi / 2));
        for (int e = -1; e <= 1; e += 2) Part(head, eyeBit!, new Vector3(e * .036f, .152f, -.098f), default);
        number = new Label3D
        {
            Text = (id % 11 + 1).ToString(), FontSize = 96, PixelSize = .0034f, OutlineSize = 10, Shaded = false,
            Position = new(0, .21f, .127f), AlphaCut = Label3D.AlphaCutMode.Discard,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        spine.AddChild(number);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            shoulder[i] = Pivot(spine, side * .2f, .415f, 0);
            Part(shoulder[i], armMesh!);
            elbow[i] = Pivot(shoulder[i], 0, -.30f, 0);
            Part(elbow[i], foreMesh!);
            hip[i] = Pivot(hips, side * HipX, HipY, 0);
            Part(hip[i], thighMesh!);
            knee[i] = Pivot(hip[i], 0, -Thigh, 0);
            Part(knee[i], shinMesh!);
            ankle[i] = Pivot(knee[i], 0, -Shin, 0);
            Part(ankle[i], bootMesh!);
        }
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

    private MeshInstance3D Part(Node3D parent, ArrayMesh mesh, Vector3 at = default, Vector3 rotation = default)
    {
        var instance = new MeshInstance3D { Mesh = mesh, Position = at, Rotation = rotation };
        parent.AddChild(instance);
        parts.Add(instance);
        return instance;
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
        var hairColor = Hair[(id * 5 + 1) % Hair.Length];
        int style = (id * 3 + id / 4) % hairMeshes.Length;
        for (int h = 0; h < hair.Count; h++) hair[h].Visible = h == style;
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
                string slot = ((ArrayMesh)part.Mesh).SurfaceGetName(s);
                part.SetSurfaceOverrideMaterial(s, slot switch
                {
                    "Shirt" => keeper ? Cloth(shirt, shirt.Darkened(.2f), 0) : Cloth(shirt, shirt.Luminance > .6f ? shirt.Darkened(.14f) : shirt.Lightened(.12f), pattern),
                    "Sleeve" => Cloth(shirt, shirt, 0),
                    "Shorts" => Material(slot, shorts),
                    "Socks" => Material(slot, sock),
                    "Hair" => Material(slot, hairColor),
                    "Collar" => Material(slot, shirt.Darkened(.28f)),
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
            p.Keeper, sliding, gaze, p.Keeper ? Reach(p, match) : 0, cheer, sad, altitude);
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
        var thigh = new float[2]; var shin = new float[2]; var foot = new float[2];
        var arm = new float[2]; var armOut = new float[2]; var fore = new float[2];
        float stance = .06f + .04f * run + .1f * p.Shield + (p.Keeper ? .3f : 0);
        float baseKnee = .12f + (p.Keeper ? .4f : 0) + .12f * p.Shield;
        float swing = amp * (p.Carry ? .85f : 1);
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
            float armSwing = -swing * (.55f + .9f * run) * Mathf.Cos(phase);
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
        hips.Position = new(0, y, 0);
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

    // ----- Shared tapered meshes -----
    private static void BuildMeshes()
    {
        if (pelvisMesh != null) return;
        pelvisMesh = Build(S("Shorts", Y(-.17f, .168f, .112f), Y(-.1f, .182f, .12f), Y(-.02f, .176f, .115f), Y(.05f, .165f, .108f), Y(.085f, .155f, .1f)));
        torsoMesh = Build(
            S("Shirt", Y(-.13f, .17f, .11f), Y(-.03f, .158f, .1f), Y(.1f, .16f, .1f), Y(.2f, .18f, .108f), Y(.3f, .205f, .12f),
                Y(.38f, .224f, .124f), Y(.44f, .214f, .11f), Y(.475f, .165f, .088f), Y(.497f, .098f, .072f), Y(.505f, .07f, .062f)),
            S("Collar", Y(.462f, .087f, .078f), Y(.49f, .08f, .072f), Y(.515f, .073f, .067f)));
        neckMesh = Build(S("Skin", Y(-.02f, .064f, .064f), Y(.05f, .056f, .056f), Y(.12f, .052f, .054f)));
        headMesh = Build(S("Skin", Y(-.012f, .042f, .056f, -.012f), Y(.03f, .068f, .08f, -.008f), Y(.07f, .08f, .094f), Y(.11f, .086f, .102f, .004f),
                Y(.16f, .09f, .108f, .006f), Y(.2f, .084f, .1f, .004f), Y(.24f, .064f, .078f), Y(.268f, .034f, .046f), Y(.28f, .01f, .012f)));
        hairMeshes = [
            Build(S("Hair", Y(.12f, 0.108f, 0.120f, .008f), Y(.17f, 0.111f, 0.128f, .014f), Y(.225f, 0.100f, 0.114f, .01f), Y(.268f, 0.059f, 0.074f, .006f), Y(.286f, .008f, .01f))),
            Build(S("Hair", Y(.06f, 0.111f, 0.126f, .022f), Y(.13f, 0.122f, 0.138f, .022f), Y(.19f, 0.118f, 0.134f, .016f), Y(.24f, 0.100f, 0.114f, .008f), Y(.28f, 0.064f, 0.074f), Y(.305f, .01f, .012f))),
            Build(S("Hair", Y(.13f, 0.104f, 0.119f, .005f), Y(.18f, 0.106f, 0.124f, .008f), Y(.23f, 0.089f, 0.102f, .004f), Y(.27f, 0.050f, 0.062f, .002f), Y(.282f, .008f, .01f)))];
        eyeBit = Build(S("Eye", Y(-.008f, .002f, .002f), Y(0f, .011f, .008f), Y(.008f, .002f, .002f)));
        faceBit = Build(S("Skin", Y(-.03f, .004f, .004f), Y(-.01f, .02f, .02f), Y(.02f, .026f, .026f), Y(.05f, .012f, .012f), Y(.06f, .002f, .002f)));
        earBit = Build(S("Skin", Y(-.025f, .006f, .014f), Y(0f, .016f, .024f), Y(.025f, .008f, .016f)));
        armMesh = Build(S("Skin", Y(.045f, .036f, .036f), Y(.0f, .056f, .056f), Y(-.1f, .054f, .054f), Y(-.2f, .046f, .046f), Y(-.3f, .04f, .04f), Y(-.325f, .028f, .028f)),
            S("Sleeve", Y(.05f, .05f, .05f), Y(.015f, .069f, .067f), Y(-.05f, .068f, .066f), Y(-.12f, .064f, .062f), Y(-.158f, .063f, .06f)));
        foreMesh = Build(S("Skin", Y(.03f, .04f, .04f), Y(-.04f, .045f, .045f), Y(-.15f, .038f, .038f), Y(-.25f, .029f, .029f), Y(-.275f, .024f, .024f)),
            S("Hand", Y(-.255f, .03f, .02f), Y(-.3f, .042f, .028f), Y(-.35f, .036f, .024f), Y(-.385f, .016f, .012f)));
        thighMesh = Build(S("Skin", Y(.05f, .09f, .09f), Y(-.02f, .103f, .103f), Y(-.15f, .096f, .096f), Y(-.28f, .08f, .08f), Y(-.38f, .064f, .064f), Y(-.435f, .05f, .05f)),
            S("Shorts", Y(.06f, .108f, .108f), Y(-.03f, .118f, .118f), Y(-.14f, .122f, .122f), Y(-.22f, .12f, .12f), Y(-.235f, .118f, .118f)));
        shinMesh = Build(S("Skin", Y(.035f, .05f, .05f), Y(-.06f, .056f, .056f), Y(-.2f, .047f, .05f, .012f), Y(-.35f, .037f, .037f), Y(-.4f, .034f, .034f)),
            S("Socks", Y(-.075f, .06f, .06f), Y(-.15f, .062f, .064f, .012f), Y(-.2f, .054f, .058f, .012f), Y(-.32f, .042f, .042f), Y(-.4f, .039f, .039f), Y(-.415f, .037f, .037f)));
        bootMesh = Build(S("Boots", Z(.10f, .033f, .035f, -.03f), Z(.07f, .042f, .05f, -.02f), Z(.0f, .047f, .045f, -.025f),
            Z(-.07f, .05f, .038f, -.032f), Z(-.14f, .048f, .03f, -.04f), Z(-.21f, .035f, .02f, -.05f), Z(-.235f, .015f, .01f, -.056f)));
    }

    private static Rg Y(float t, float a, float b, float off = 0) => (t, a, b, off, false);
    private static Rg Z(float t, float a, float b, float off) => (t, a, b, off, true);
    private static (string, Rg[]) S(string slot, params Rg[] rings) => (slot, rings);

    // Each surface is a lofted ellipse stack; the last ring tapers shut so joints read as rounded.
    private static ArrayMesh Build(params (string slot, Rg[] rings)[] surfaces)
    {
        var mesh = new ArrayMesh();
        const int n = 20;
        foreach (var (slot, rings) in surfaces)
        {
            var st = new SurfaceTool();
            st.Begin(Godot.Mesh.PrimitiveType.Triangles);
            foreach (var r in rings)
                for (int i = 0; i < n; i++)
                {
                    float angle = i * Mathf.Tau / n, c = Mathf.Cos(angle) * r.a, s = Mathf.Sin(angle) * r.b;
                    st.AddVertex(r.z ? new Vector3(c, r.off + s, r.t) : new Vector3(c, r.t, r.off + s));
                }
            for (int k = 0; k < rings.Length - 1; k++)
                for (int i = 0; i < n; i++)
                {
                    int v0 = k * n + i, v1 = k * n + (i + 1) % n, v2 = (k + 1) * n + (i + 1) % n, v3 = (k + 1) * n + i;
                    int[] quad = [v0, v2, v1, v0, v3, v2];
                    foreach (int v in quad) st.AddIndex(v);
                }
            st.GenerateNormals();
            st.Commit(mesh);
            mesh.SurfaceSetName(mesh.GetSurfaceCount() - 1, slot);
        }
        return mesh;
    }
}
