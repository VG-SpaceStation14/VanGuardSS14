#nullable enable
using Content.Shared._VanGuard.CharacterHeadshot;

namespace Content.IntegrationTests.Tests._VanGuard.CharacterHeadshot;

[TestFixture]
public sealed class CharacterHeadshotUrlTest
{
    [Test]
    public void NormalizesHttpsUrl()
    {
        Assert.That(
            CharacterHeadshotUrl.TryNormalize(
                "  https://i.pinimg.com/736x/aa/bb/image.jpg?token=abc#section  ",
                out var normalized),
            Is.True);
        Assert.That(normalized, Is.EqualTo("https://i.pinimg.com/736x/aa/bb/image.jpg?token=abc"));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not a url")]
    [TestCase("http://i.pinimg.com/image.jpg")]
    [TestCase("ftp://i.pinimg.com/image.jpg")]
    [TestCase("https://user:pass@i.pinimg.com/image.jpg")]
    [TestCase("https://i.pinimg.com:8443/image.jpg")]
    [TestCase("https://127.0.0.1/image.jpg")]
    [TestCase("https://[::1]/image.jpg")]
    public void RejectsInvalidUrls(string url)
    {
        Assert.That(CharacterHeadshotUrl.TryNormalize(url, out _), Is.False);
    }

    [Test]
    public void RejectsTooLongUrl()
    {
        var url = "https://i.pinimg.com/" + new string('a', CharacterHeadshotUrl.MaxLength + 1);

        Assert.That(CharacterHeadshotUrl.TryNormalize(url, out _), Is.False);
    }

    [Test]
    public void ParsesAndMatchesExactAllowedHosts()
    {
        var hosts = CharacterHeadshotUrl.ParseAllowedHosts(" I.PINIMG.COM, i.imgur.com; ");

        Assert.Multiple(() =>
        {
            Assert.That(hosts, Is.EquivalentTo(new[] { "i.pinimg.com", "i.imgur.com" }));
            Assert.That(
                CharacterHeadshotUrl.IsAllowedHost("https://i.pinimg.com/image.jpg", hosts),
                Is.True);
            Assert.That(
                CharacterHeadshotUrl.IsAllowedHost("https://I.PINIMG.COM/image.jpg", hosts),
                Is.True);
            Assert.That(
                CharacterHeadshotUrl.IsAllowedHost("https://evil.i.pinimg.com/image.jpg", hosts),
                Is.False);
            Assert.That(
                CharacterHeadshotUrl.IsAllowedHost("https://i.pinimg.com.evil.test/image.jpg", hosts),
                Is.False);
        });
    }
}
