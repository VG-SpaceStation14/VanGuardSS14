#nullable enable
using System.IO;
using Content.Server._VanGuard.CharacterHeadshot;
using Content.Shared._VanGuard.CharacterHeadshot;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._VanGuard.CharacterHeadshot;

[TestFixture]
public sealed class CharacterHeadshotImageProcessorTest
{
    [Test]
    public void ProcessesAndResizesValidImage()
    {
        var input = CreateImage(512, 256);
        var result = CharacterHeadshotImageProcessor.Process(input);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Error, Is.EqualTo(CharacterHeadshotError.None));
        Assert.That(result.Image, Is.Not.Null);
        Assert.That(result.Image!.Length, Is.LessThanOrEqualTo(CharacterHeadshotImageProcessor.MaxOutputBytes));

        using var output = Image.Load<Rgba32>(result.Image);
        Assert.Multiple(() =>
        {
            Assert.That(output.Width, Is.EqualTo(256));
            Assert.That(output.Height, Is.EqualTo(128));
            Assert.That(Image.DetectFormat(result.Image), Is.InstanceOf<SixLabors.ImageSharp.Formats.Jpeg.JpegFormat>());
        });
    }

    [Test]
    public void RejectsCorruptData()
    {
        var result = CharacterHeadshotImageProcessor.Process([1, 2, 3, 4, 5]);

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Is.EqualTo(CharacterHeadshotError.InvalidImage));
    }

    [Test]
    public void RejectsUnsupportedImageFormat()
    {
        using var image = new Image<Rgba32>(32, 32);
        using var stream = new MemoryStream();
        image.SaveAsGif(stream);

        var result = CharacterHeadshotImageProcessor.Process(stream.ToArray());

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Is.EqualTo(CharacterHeadshotError.InvalidImage));
    }

    [Test]
    public void RejectsTooWideImage()
    {
        var input = CreateImage(CharacterHeadshotImageProcessor.MaxSourceSide + 1, 1);
        var result = CharacterHeadshotImageProcessor.Process(input);

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Is.EqualTo(CharacterHeadshotError.TooLarge));
    }

    private static byte[] CreateImage(int width, int height)
    {
        using var image = new Image<Rgba32>(width, height, new Rgba32(180, 90, 40, 128));
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }
}
