using System;
using System.IO;
using System.Security.Cryptography;
using Content.Shared._VanGuard.CharacterHeadshot;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Content.Server._VanGuard.CharacterHeadshot;

public readonly record struct CharacterHeadshotImageResult(
    byte[]? Image,
    string Hash,
    CharacterHeadshotError Error)
{
    public bool Success => Image != null;

    public static CharacterHeadshotImageResult Fail(CharacterHeadshotError error)
    {
        return new CharacterHeadshotImageResult(null, string.Empty, error);
    }
}

/// <summary>
/// Validates and normalizes untrusted headshot data before it is cached or sent to clients.
/// </summary>
public static class CharacterHeadshotImageProcessor
{
    public const int MaxSourceSide = 4096;
    public const int MaxSourcePixels = 4_000_000;
    public const int MaxOutputSide = 256;
    public const int MaxOutputBytes = 128 * 1024;
    private const int JpegQuality = 85;

    public static CharacterHeadshotImageResult Process(byte[] data)
    {
        if (data.Length == 0)
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);

        try
        {
            var format = Image.DetectFormat(data);
            if (format is not JpegFormat and not PngFormat and not WebpFormat)
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);

            var info = Image.Identify(data);
            if (info == null || info.Width <= 0 || info.Height <= 0)
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);

            if (info.Width > MaxSourceSide ||
                info.Height > MaxSourceSide ||
                (long) info.Width * info.Height > MaxSourcePixels)
            {
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.TooLarge);
            }

            if (info.FrameMetadataCollection.Count > 1)
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);

            using var image = Image.Load<Rgba32>(new DecoderOptions { MaxFrames = 1 }, data);
            if (image.Frames.Count > 1)
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);

            image.Mutate(x => x.AutoOrient().BackgroundColor(new Rgba32(26, 26, 26, 255)));

            image.Metadata.ExifProfile = null;
            image.Metadata.XmpProfile = null;
            image.Metadata.IccProfile = null;
            image.Metadata.IptcProfile = null;
            image.Metadata.CicpProfile = null;

            if (image.Width > MaxOutputSide || image.Height > MaxOutputSide)
            {
                image.Mutate(x => x.Resize(new ResizeOptions
                {
                    Size = new Size(MaxOutputSide, MaxOutputSide),
                    Mode = ResizeMode.Max,
                    Sampler = KnownResamplers.Lanczos3,
                }));
            }

            using var output = new MemoryStream();
            image.SaveAsJpeg(output, new JpegEncoder { Quality = JpegQuality });

            if (output.Length == 0 || output.Length > MaxOutputBytes)
                return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.TooLarge);

            var bytes = output.ToArray();
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            return new CharacterHeadshotImageResult(bytes, hash, CharacterHeadshotError.None);
        }
        catch (Exception)
        {
            return CharacterHeadshotImageResult.Fail(CharacterHeadshotError.InvalidImage);
        }
    }
}
