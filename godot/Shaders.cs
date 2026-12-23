using Godot;
using System.Collections.Generic;

// Shaders and pictures are loaded once and shared. Every material is its own instance.
internal static class Shaders
{
    private static readonly Dictionary<string, Shader> Loaded = new();
    private static readonly Dictionary<string, Texture2D> Pictures = new();

    public static ShaderMaterial Material(string name)
    {
        if (!Loaded.TryGetValue(name, out var shader)) Loaded[name] = shader = GD.Load<Shader>($"res://shaders/{name}.gdshader");
        return new ShaderMaterial { Shader = shader };
    }

    public static Texture2D Picture(string name)
    {
        if (!Pictures.TryGetValue(name, out var picture)) Pictures[name] = picture = GD.Load<Texture2D>("res://textures/" + name);
        return picture;
    }
}
