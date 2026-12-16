using System.IO;
using Content.Shared._VanGuard.Mood;
using NUnit.Framework;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Tests.Shared._VanGuard.Mood;

[TestFixture]
[TestOf(typeof(MoodProfilePrototype))]
public sealed class MoodProfilePrototypeTest : ContentUnitTest
{
    private static readonly ProtoId<MoodProfilePrototype> TestProfile = "TestMoodProfile";

    private const string Prototypes = @"
- type: alert
  id: TestMoodAlert0
  icons: []

- type: alert
  id: TestMoodAlert1
  icons: []

- type: alert
  id: TestMoodAlert2
  icons: []

- type: alert
  id: TestMoodAlert3
  icons: []

- type: alert
  id: TestMoodAlert4
  icons: []

- type: vgMoodProfile
  id: TestMoodProfile
  baseline: 50
  minimum: 0
  maximum: 100
  bands:
    - threshold: 60
      name: test-mood-band-60-name
      description: test-mood-band-60-desc
      alert: TestMoodAlert2
    - threshold: 0
      name: test-mood-band-0-name
      description: test-mood-band-0-desc
      alert: TestMoodAlert0
    - threshold: 80
      name: test-mood-band-80-name
      description: test-mood-band-80-desc
      alert: TestMoodAlert3
    - threshold: 20
      name: test-mood-band-20-name
      description: test-mood-band-20-desc
      alert: TestMoodAlert1
    - threshold: 40
      name: test-mood-band-40-name
      description: test-mood-band-40-desc
      alert: TestMoodAlert4
";

    private MoodProfilePrototype _profile = default!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        IoCManager.Resolve<ISerializationManager>().Initialize();
        var prototypeManager = IoCManager.Resolve<IPrototypeManager>();
        prototypeManager.Initialize();
        prototypeManager.LoadFromStream(new StringReader(Prototypes));
        prototypeManager.ResolveResults();

        _profile = prototypeManager.Index(TestProfile);
    }

    [Test]
    public void SelectsHighestThresholdNotAboveValue()
    {
        // Bands are deliberately out of order in the test prototype. The profile must still
        // select the band with the greatest threshold not exceeding the value.
        Assert.That(_profile.GetBandIndex(0f), Is.EqualTo(1));
        Assert.That(_profile.GetBandIndex(19.9f), Is.EqualTo(1));
        Assert.That(_profile.GetBandIndex(20f), Is.EqualTo(3));
        Assert.That(_profile.GetBandIndex(50f), Is.EqualTo(4));
        Assert.That(_profile.GetBandIndex(60f), Is.EqualTo(0));
        Assert.That(_profile.GetBandIndex(80f), Is.EqualTo(2));
        Assert.That(_profile.GetBandIndex(100f), Is.EqualTo(2));
    }

    [Test]
    public void KeepsConfiguredLimits()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_profile.Baseline, Is.EqualTo(50f));
            Assert.That(_profile.Minimum, Is.EqualTo(0f));
            Assert.That(_profile.Maximum, Is.EqualTo(100f));
        }
    }
}
