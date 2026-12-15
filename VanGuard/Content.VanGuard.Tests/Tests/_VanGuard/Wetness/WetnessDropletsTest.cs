#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._VanGuard.Wetness;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Wetness;
using Content.Shared.Body;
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

        await MakePartBleed(mob, "Torso");

        await RunTicksSync(10);

        Assert.That(await CountClientDroplets(), Is.GreaterThan(0), "a bleeding mob must drip");

        var colors = await GetClientDropletColors();
        Assert.That(colors, Is.Not.Empty);
        Assert.That(colors.Any(c => c.R > c.B), Is.True,
            "bleed droplets must use the blood colour, not the water colour");
    }

    [Test]
    public async Task AlienBloodDripsInItsOwnColour()
    {
        var mob = await SpawnMob("MobVox");

        await MakePartBleed(mob, "Torso");

        await RunTicksSync(10);

        var colors = await GetClientDropletColors();
        Assert.That(colors, Is.Not.Empty);
        Assert.That(colors.Any(c => c.B > c.R), Is.True,
            "ammonia-blooded species must drip blue droplets instead of human red");
    }

    [Test]
    public async Task DropletsSpawnInsideTheSpriteBounds()
    {
        var mob = await SpawnMob();
        await Wet(mob);
        await RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var clientMob = ToClientUid(mob);
            Assert.That(CEntMan.TryGetComponent<SpriteComponent>(clientMob, out var mobSprite), Is.True);
            var bounds = CEntMan.System<SpriteSystem>().GetLocalBounds((clientMob, mobSprite!));
            var mobPosition = CEntMan.GetComponent<TransformComponent>(clientMob).WorldPosition;

            var inside = 0;
            var query = CEntMan.EntityQueryEnumerator<TransformComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out var xform, out var meta))
            {
                if (meta.EntityPrototype?.ID != DropletPrototype)
                    continue;

                var local = xform.WorldPosition - mobPosition;
                Assert.That(local.X, Is.InRange(bounds.Left - 0.01f, bounds.Right + 0.01f),
                    "droplets must not spawn outside the sprite horizontally");
                Assert.That(local.Y, Is.InRange(bounds.Bottom - 0.01f, bounds.Top + 0.01f),
                    "droplets must not spawn outside the sprite vertically");
                inside++;
            }

            Assert.That(inside, Is.GreaterThan(0), "the test needs at least one droplet to be meaningful");
        });
    }

    /// <summary>
    ///     Makes a body part bleed. Anatomy mobs drip from the wounded part, so the part has to
    ///     carry the bleeding instead of the bloodstream as a whole.
    /// </summary>
    private async Task MakePartBleed(EntityUid mob, string partId)
    {
        await Server.WaitPost(() =>
        {
            var anatomy = SEntMan.GetComponent<MedicalAnatomyComponent>(mob);
            var body = SEntMan.GetComponent<BodyComponent>(mob);
            Assert.That(body.Organs, Is.Not.Null);

            var found = false;
            foreach (var organ in body.Organs!.ContainedEntities)
            {
                if (!SEntMan.TryGetComponent<MedicalPartComponent>(organ, out var part))
                    continue;

                if (part.Part.Id != partId)
                    continue;

                part.BleedRate = 5f;
                SEntMan.Dirty(organ, part);
                found = true;
            }

            Assert.That(found, Is.True, $"the mob must have a {partId} part");
            Assert.That(anatomy, Is.Not.Null);
        });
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

    private async Task<EntityUid> SpawnMob(string prototype = "MobHuman")
    {
        var map = await Pair.CreateTestMap();
        EntityUid mob = default;

        await Server.WaitPost(() => mob = SSpawnAtPosition(prototype, new EntityCoordinates(map.Grid, Vector2.Zero)));
        await RunTicksSync(3);

        return mob;
    }
}
