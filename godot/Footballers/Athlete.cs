using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// One footballer on the pitch: body, face, kit and the markers under his feet. AthleteLook.cs says who he is, AthleteFrame.cs samples a player from the
// simulation, AthletePose.cs turns that sample into a pose, and Rig.cs puts the pose on the skeleton.
internal sealed partial class Athlete
{
    private readonly Node3D body;
    private Rig rig = null!;
    private readonly float[] reaching = new float[2];
    private readonly Dictionary<(MotionClip, bool), Vector3> strikes = new();
    private float sink, dirt = -1;
    private Vector3 trail, trailRate;
    private readonly Marker ring, nextRing;
    private readonly MeshInstance3D chevron;
    private readonly MeshInstance3D? prop;
    private readonly int id;

    // id: 0 to 21 are the players, then the referee and his assistants, then the coaches and substitutes.
    public Athlete(Node3D parent, int id)
    {
        this.id = id;
        body = new Node3D();
        parent.AddChild(body);
        Become(-1, id);
        var color = Palette.Markers[id / 11 % 2];
        ring = new(parent, color, .5f, .045f, .3f, 1, true);
        nextRing = new(parent, color, .44f, .028f, .06f, .62f, false, 8);
        var tint = Shaders.Material("pointer");
        tint.SetShaderParameter("tint", color);
        chevron = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * 2 }, MaterialOverride = tint, ExtraCullMargin = 2, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        parent.AddChild(chevron);
        if (id is < 22 or >= Tape.People) return;
        // A card for the referee, a flag for the assistants.
        prop = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = id == 22 ? new(.075f, .105f, .002f) : new(.30f, .26f, .004f) },
            MaterialOverride = new StandardMaterial3D { Roughness = .5f, AlbedoColor = new Color("f4631e") },
            Visible = id > 22
        };
        body.AddChild(prop);
        if (id == 22) return;
        prop.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = .008f, BottomRadius = .009f, Height = .52f, RadialSegments = 8, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { Roughness = .5f, AlbedoColor = new Color("23262c") },
            Position = new(-.15f, -.13f, 0)
        });
    }

    public bool Shown => body.Visible;

    public void Visible(bool on)
    {
        body.Visible = on;
        if (!on) ring.Visible = nextRing.Visible = chevron.Visible = false;
    }
}
