#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Weapons.Ranged.Components;
using Content.Shared.Temperature.Components;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard.WorldVfx;

[TestFixture]
public sealed class GunHeatTest : GameTest
{
    [Test]
    public async Task GunHeatShadersAndBaseWeaponsExist()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("GunHeat")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("GunHeatInhand")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("GunHeatInhandDisplaced")), Is.True);
            Assert.That(prototypes.HasIndex(new ProtoId<ShaderPrototype>("GunHeatInhandDisplacedStencil")), Is.True);
        });

        var map = await Pair.CreateTestMap();
        EntityUid rifle = default;
        EntityUid laser = default;
        await Server.WaitPost(() =>
        {
            rifle = SSpawnAtPosition("WeaponRifleAk", map.GridCoords);
            laser = SSpawnAtPosition("WeaponLaserGun", map.GridCoords);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<GunHeatComponent>(rifle), Is.True);
            Assert.That(SEntMan.HasComponent<GunHeatComponent>(laser), Is.True);
            Assert.That(SEntMan.HasComponent<TemperatureComponent>(rifle), Is.True);
            var temp = SEntMan.GetComponent<TemperatureComponent>(rifle);
            var heat = SEntMan.GetComponent<GunHeatComponent>(rifle);
            Assert.That(temp.HeatCapacity, Is.GreaterThan(0f));
            Assert.That(heat.TemperaturePerShot, Is.GreaterThan(0f));
        });
    }
}
