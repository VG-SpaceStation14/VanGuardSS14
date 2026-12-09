#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._VanGuard.Wetness;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.IntegrationTests.Fixtures;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Wetness;

[TestFixture]
[NonParallelizable]
public sealed class WetnessDropletsTest : GameTest
{
    private const string DropletPrototype = "EffectDroplet";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task WetMobDripsClientSideOnly()
    {
        var mob = await SpawnMob();

        Assert.That(await CountClientDroplets(), Is.Zero, "a dry mob must not drip");

        await Wet(mob);
        await RunTicksSync(10);

        Assert.That(await CountClientDroplets(), Is.GreaterThan(0), "a wet mob must drip");
        Assert.That(await CountServerDroplets(), Is.Zero, "visual droplets must stay client-side");
    }

    [Test]
    public async Task DryingStopsTheDroplets()
    {
        var mob = await SpawnMob();
        await Wet(mob);
        await RunTicksSync(10);
        Assert.That(await CountClientDroplets(), Is.GreaterThan(0));

        await Server.WaitPost(() =>
        {
            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            SEntMan.System<WetnessSystem>().SetWetness((mob, wetness), 0f);
        });

        await RunSeconds(2f);

        Assert.That(await CountClientDroplets(), Is.Zero, "droplets must expire once the mob is dry");
    }

    [Test]
    public async Task BleedingMobDripsBloodAndNotWater()
    {
        var mob = await SpawnMob();
        Assert.That(await CountClientDroplets(), Is.Zero);

        await Server.WaitPost(() =>
        {
            var bloodstream = SEntMan.GetComponent<BloodstreamComponent>(mob);
            SEntMan.System<BloodstreamSystem>().TryModifyBleedAmount((mob, bloodstream), 5f);
        });

        await RunTicksSync(10);

        Assert.That(await CountClientDroplets(), Is.GreaterThan(0), "a bleeding mob must drip");

        var colors = await GetClientDropletColors();
        Assert.That(colors, Is.Not.Empty);
        Assert.That(colors.Any(c => c.R > c.B), Is.True,
            "bleed droplets must use the blood colour, not the water colour");
    }

    private async Task Wet(EntityUid mob)
    {
        await Server.WaitPost(() =>
        {
            var wetness = SEntMan.GetComponent<WetnessComponent>(mob);
            SEntMan.System<WetnessSystem>().SetWetness((mob, wetness), 1f);
        });
    }

    private async Task<int> CountClientDroplets()
    {
        var count = 0;
        await Client.WaitAssertion(() =>
        {
            var query = CEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == DropletPrototype)
                    count++;
            }
        });

        return count;
    }

    private async Task<int> CountServerDroplets()
    {
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == DropletPrototype)
                    count++;
            }
        });

        return count;
    }

    private async Task<List<Color>> GetClientDropletColors()
    {
        var colors = new List<Color>();
        await Client.WaitAssertion(() =>
        {
            var query = CEntMan.EntityQueryEnumerator<SpriteComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out var sprite, out var meta))
            {
                if (meta.EntityPrototype?.ID == DropletPrototype)
                    colors.Add(sprite.Color);
            }
        });

        return colors;
    }

    private async Task<EntityUid> SpawnMob()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() => mob = SSpawnAtPosition("MobHuman", new EntityCoordinates(map.Grid, Vector2.Zero)));
        await RunTicksSync(3);

        return mob;
    }
}
