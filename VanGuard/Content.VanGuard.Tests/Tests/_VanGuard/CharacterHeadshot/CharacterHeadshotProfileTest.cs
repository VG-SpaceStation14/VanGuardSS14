#nullable enable
using Content.Shared.Preferences;

namespace Content.IntegrationTests.Tests._VanGuard.CharacterHeadshot;

[TestFixture]
public sealed class CharacterHeadshotProfileTest
{
    [Test]
    public void HeadshotUrlIsCopiedAndCompared()
    {
        var profile = new HumanoidCharacterProfile()
            .WithHeadshotUrl("https://i.pinimg.com/image.jpg");

        var copy = profile.Clone();

        Assert.Multiple(() =>
        {
            Assert.That(copy.HeadshotUrl, Is.EqualTo("https://i.pinimg.com/image.jpg"));
            Assert.That(copy, Is.EqualTo(profile));
            Assert.That(profile.WithFlavorText("new description").HeadshotUrl,
                Is.EqualTo("https://i.pinimg.com/image.jpg"));
        });
    }
}
