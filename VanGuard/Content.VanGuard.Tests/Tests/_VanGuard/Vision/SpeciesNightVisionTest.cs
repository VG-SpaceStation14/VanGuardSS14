#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Overlays;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Vision;

[TestFixture]
public sealed class SpeciesNightVisionTest : GameTest
{
    [Test]
    public async Task NightSightedSpeciesHaveLowLightVision()
    {
        var map = await Pair.CreateTestMap();
        EntityUid vulpkanin = default;
        EntityUid tajaran = default;
        EntityUid arachnid = default;
        EntityUid moth = default;

        await Server.WaitPost(() =>
        {
            vulpkanin = SSpawnAtPosition("MobVulpkanin", map.GridCoords);
            tajaran = SSpawnAtPosition("MobTajaran", map.GridCoords);
            arachnid = SSpawnAtPosition("MobArachnid", map.GridCoords);
            moth = SSpawnAtPosition("MobMoth", map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            foreach (var uid in new[] { vulpkanin, tajaran, arachnid, moth })
            {
                Assert.That(SEntMan.TryGetComponent<NightVisionComponent>(uid, out var vision), Is.True);
                Assert.That(vision!.RelayOverlay, Is.False);
                Assert.That(vision.Prioritized, Is.False);
                Assert.That(vision.LightingColor.A, Is.EqualTo(0x10 / 255f).Within(0.001f));
                Assert.That(vision.Shader, Is.EqualTo("FutureNightVisionPassive"));
                Assert.That(vision.EffectPrototype, Is.Not.Null);
            }
        });
    }
}
