#if TOOLS
using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace TEngine.Editor;

/// <summary>Make an external ImageTexture resource and one Godot AtlasTexture per sprite.</summary>
internal static class AtlasBuilder
{
    public static void BuildSelection()
    {
        var sprites = new SortedDictionary<string,Image>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var path in EditorInterface.Singleton.GetSelectedPaths())
            {
                if (Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".webp" or ".jpg")) continue;
                string name = Path.GetFileNameWithoutExtension(path);
                if (sprites.ContainsKey(name)) throw new InvalidDataException($"图集中存在同名图片 {name}");
                var image = Image.LoadFromFile(path);
                if (image == null || image.IsEmpty()) throw new IOException(path);
                sprites.Add(name,image);
            }
            string output = $"res://Game/Atlases/Atlas-{Guid.NewGuid():N}";
            Pack(sprites,output);
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
            GD.Print($"[Atlas] {sprites.Count} images, output {output}");
        }
        catch (Exception e) { GD.PushError(e.Message); }
        finally { foreach (var image in sprites.Values) image.Dispose(); }
    }

    private static void Pack(SortedDictionary<string,Image> sprites, string output)
    {
        if (sprites.Count == 0) throw new InvalidDataException("请先在文件系统中选择 PNG、WebP 或 JPG 图片。");
        const int maximum = 4096, pad = 2;
        var regions = new Dictionary<string,Rect2I>();
        int x=pad, y=pad, height=0, width=0;
        foreach (var (name,image) in sprites)
        {
            int w=image.GetWidth(), h=image.GetHeight();
            if (w > maximum - pad*2 || h > maximum - pad*2) throw new InvalidDataException($"Image too large: {name}");
            if (x + w + pad > maximum) { x=pad; y+=height+pad*2; height=0; }
            if (y + h + pad > maximum) throw new InvalidDataException("Atlas exceeds 4096 px. Split the selection.");
            regions.Add(name, new Rect2I(x,y,w,h));
            x += w+pad*2;
            height = Math.Max(height,h);
            width = Math.Max(width,x-pad);
        }
        using var atlas = Image.CreateEmpty(width,y+height+pad,false,Image.Format.Rgba8);
        atlas.Fill(Colors.Transparent);
        foreach (var (name,image) in sprites)
        {
            image.Convert(Image.Format.Rgba8);
            atlas.BlitRect(image,new Rect2I(Vector2I.Zero,image.GetSize()),regions[name].Position);
        }
        var directory = ProjectSettings.GlobalizePath(output);
        if (Directory.Exists(directory)) throw new IOException("Atlas destination exists.");
        Directory.CreateDirectory(directory);
        using var texture = ImageTexture.CreateFromImage(atlas);
        string sheet = output + "/sheet.res";
        if (ResourceSaver.Save(texture,sheet) != Error.Ok) throw new IOException(sheet);
        var shared = ResourceLoader.Load<Texture2D>(sheet) ?? throw new IOException(sheet);
        foreach (var (name,region) in regions)
        {
            using var sprite = new AtlasTexture { Atlas=shared, Region=region, FilterClip=true };
            string path = output + "/" + name + ".tres";
            if (ResourceSaver.Save(sprite,path) != Error.Ok) throw new IOException(path);
        }
    }

    public static void Test()
    {
        string output = $"user://atlas-tests/{Guid.NewGuid():N}";
        using var left = Image.CreateEmpty(5,8,false,Image.Format.Rgba8);
        using var right = Image.CreateEmpty(7,6,false,Image.Format.Rgba8);
        left.Fill(Colors.Red);
        right.Fill(Colors.Blue);
        Pack(new() { ["a"]=left, ["b"]=right },output);
        var a=GD.Load<AtlasTexture>(output+"/a.tres");
        var b=GD.Load<AtlasTexture>(output+"/b.tres");
        if (a == null || b == null || a.Atlas != b.Atlas || a.Region.Intersects(b.Region) ||
            a.GetWidth()!=5 || b.GetHeight()!=6 || a.Atlas.ResourcePath != output+"/sheet.res")
            throw new InvalidDataException("Atlas references or bounds failed.");
        GD.Print("TE_ATLAS_PASS sprites=2 sheets=1");
    }
}
#endif
