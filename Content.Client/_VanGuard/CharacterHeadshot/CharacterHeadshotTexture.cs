using System;
using System.IO;
using Robust.Client.Graphics;
using Robust.Shared.Log;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._VanGuard.CharacterHeadshot;

internal static class CharacterHeadshotTexture
{
    private static readonly ISawmill Sawmill = Logger.GetSawmill("vanguard.headshot");

    public static Texture? TryLoad(byte[] data, IClyde clyde)
    {
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            using var image = Image.Load<Rgba32>(stream);
            return clyde.LoadTextureFromImage(image);
        }
        catch (Exception e)
        {
            Sawmill.Debug($"Failed to load headshot texture: {e}");
            return null;
        }
    }
}
