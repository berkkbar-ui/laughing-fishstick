using Godot;

// A mark on the grass: a ring of light, see marker.gdshader.
internal sealed class Marker
{
    private readonly MeshInstance3D quad;
    private readonly ShaderMaterial light = Shaders.Material("marker");

    public Marker(Node parent, Color tint, float radius, float width, float fill = .2f, float strength = 1, bool points = false, int dashes = 0)
    {
        float reach = radius + .45f;
        quad = new() { Mesh = new PlaneMesh { Size = Vector2.One * 2 * reach }, MaterialOverride = light, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        light.SetShaderParameter("tint", tint);
        light.SetShaderParameter("reach", reach);
        light.SetShaderParameter("radius", radius);
        light.SetShaderParameter("width", width);
        light.SetShaderParameter("fill", fill);
        light.SetShaderParameter("strength", strength);
        light.SetShaderParameter("point", points ? 1 : 0);
        light.SetShaderParameter("dashes", dashes);
        parent.AddChild(quad);
    }

    public bool Visible { get => quad.Visible; set => quad.Visible = value; }

    // heading: the direction in which it points.
    public void Place(Vector3 at, float heading = 0) => (quad.Position, quad.Rotation) = (at with { Y = .035f }, new(0, heading, 0));
}
