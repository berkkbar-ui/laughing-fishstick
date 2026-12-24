using Godot;
using System.Collections.Generic;

// Shaders and pictures are loaded once and shared. Every material is its own instance.
internal static class Shaders
{
    private static readonly Dictionary<string, Shader> Loaded = new();
    private static readonly Dictionary<string, Texture2D> Pictures = new();

    // A missing file is a build mistake: say so at once rather than draw the wrong picture.
    private static T Load<T>(string path) where T : Resource => GD.Load<T>(path) ?? throw new System.IO.FileNotFoundException(path);

    public static ShaderMaterial Material(string name)
    {
        if (!Loaded.TryGetValue(name, out var shader)) Loaded[name] = shader = Load<Shader>($"res://shaders/{name}.gdshader");
        return new ShaderMaterial { Shader = shader };
    }

    public static Texture2D Picture(string name)
    {
        if (!Pictures.TryGetValue(name, out var picture)) Pictures[name] = picture = Load<Texture2D>("res://textures/" + name);
        return picture;
    }
}
