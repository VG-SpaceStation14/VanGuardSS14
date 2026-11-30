#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Buckle.Systems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server._VanGuard.Arrivals.Components;
using Content.Server._VanGuard.Arrivals.Systems;
using Content.Shared._VanGuard.CCVars;
using Content.Shared.Buckle.Components;
using Content.Shared.CCVar;
using Content.Shared.Corvax.TTS;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Content.Shared.Shuttles.Components;
using Content.Shared.Spawners.Components;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using ArrivalsShuttleComponent = Content.Server._VanGuard.Arrivals.Components.ArrivalsShuttleComponent;

namespace Content.IntegrationTests.Tests._VanGuard.Arrivals;

/// <summary>
/// Covers the state machine and spawn routing of the late-arrivals shuttle without waiting
/// for real FTL travel. The shuttle map is a tiny grid so the tests stay cheap.
/// </summary>
[TestFixture]
[TestOf(typeof(ArrivalsSystem))]
public sealed class ArrivalsTest : GameTest
{
    private const string ShuttleTestMap = "/Maps/_VanGuard/Shuttles/NT - Arrivals.yml";

    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = true,
        Dirty = true,
    };

    [SetUp]
    public async Task StartTestRound()
    {
        var cfg = Server.CfgMan;
        cfg.SetCVar(CCVars.GameDummyTicker, false);
        cfg.SetCVar(CCVars.GameLobbyEnabled, false);
        cfg.SetCVar(CCVars.GameMap, "Empty");
        cfg.SetCVar(CCVars.ArrivalsShuttles, false);
        cfg.SetCVar(VGCCVars.ArrivalsEnabled, true);
        cfg.SetCVar(VGCCVars.ArrivalsShuttlePath, ShuttleTestMap);
        cfg.SetCVar(VGCCVars.ArrivalsStartupTime, 0.1f);
        cfg.SetCVar(VGCCVars.ArrivalsTravelTime, 0.1f);
        cfg.SetCVar(VGCCVars.ArrivalsReturnTime, 0.1f);

        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() => ticker.RestartRound());
        await RunTicksSync(10);

        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
    }

    private ArrivalsSystem Arrivals => Server.System<ArrivalsSystem>();

    private EntityUid GetStation()
    {
        var query = SEntMan.EntityQueryEnumerator<StationDataComponent>();
        Assert.That(query.MoveNext(out var station, out _), Is.True, "The test map should have a station.");
        return station;
    }

    private EntityUid GetStationGrid(EntityUid station)
    {
        var data = SComp<StationDataComponent>(station);
        Assert.That(data.Grids, Is.Not.Empty);
        return data.Grids.First();
    }

    private async Task<EntityUid> SpawnLateJoin(EntityUid station)
    {
        EntityUid? spawned = null;

        await Server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male);
            spawned = SEntMan.System<StationSpawningSystem>()
                .SpawnPlayerCharacterOnStation(station, "Passenger", profile);
        });

        Assert.That(spawned, Is.Not.Null,
            "The late join should have been spawned on an arrivals shuttle.");
        Assert.That(spawned!.Value, Is.Not.EqualTo(EntityUid.Invalid));
        return spawned.Value;
    }

    private async Task<(EntityUid Shuttle, ArrivalsShuttleComponent Comp)> GetAcceptingShuttle(EntityUid station)
    {
        EntityUid shuttle = default;
        ArrivalsShuttleComponent? comp = null;

        await Server.WaitAssertion(() =>
        {
            Assert.That(Arrivals.TryGetAcceptingShuttle(station, out shuttle, out comp), Is.True,
                "The station should have an arrivals shuttle accepting passengers.");
            Assert.That(comp, Is.Not.Null);
        });

        return (shuttle, comp!);
    }

    private async Task MoveToStation(EntityUid mob, EntityUid station)
    {
        var grid = GetStationGrid(station);
        var coords = new EntityCoordinates(grid, 0.5f, 0.5f);
        await Server.WaitPost(() =>
        {
            if (SEntMan.TryGetComponent(mob, out BuckleComponent? buckle) && buckle.Buckled)
                SEntMan.System<BuckleSystem>().TryUnbuckle(mob, null, buckle, popup: false);

            SEntMan.System<SharedTransformSystem>().SetCoordinates(mob, coords);
        });
    }

    private async Task SetDocked(EntityUid shuttle, ArrivalsShuttleComponent comp)
    {
        await Server.WaitPost(() => Arrivals.SetDocked(shuttle, comp, SGameTiming.CurTime));
        Assert.That(comp.State, Is.EqualTo(ArrivalsShuttleState.Docked));
    }

    [Test]
    public async Task FirstLateJoinCreatesShuttle()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        Assert.That(comp.Station, Is.EqualTo(station));
        Assert.That(comp.State, Is.EqualTo(ArrivalsShuttleState.InFlight));
        Assert.That(SEntMan.GetComponent<TransformComponent>(mob).GridUid, Is.EqualTo(shuttle));
        Assert.That(SEntMan.HasComponent<PendingClockInComponent>(mob), Is.True);
        Assert.That(SEntMan.HasComponent<ArrivalsPassengerComponent>(mob), Is.True);
        Assert.That(SEntMan.HasComponent<AutoOrientComponent>(mob), Is.True);

        Assert.That(SEntMan.TryGetComponent<BuckleComponent>(mob, out var buckle), Is.True);
        Assert.That(buckle!.Buckled, Is.True);
        Assert.That(buckle.BuckledTo, Is.Not.Null);
        Assert.That(SEntMan.HasComponent<ArrivalsShuttleSeatComponent>(buckle.BuckledTo!.Value), Is.True);
    }

    [Test]
    public async Task SecondLateJoinUsesExistingShuttle()
    {
        var station = GetStation();
        var first = await SpawnLateJoin(station);
        var (shuttle, _) = await GetAcceptingShuttle(station);
        var second = await SpawnLateJoin(station);
        var (secondShuttle, _) = await GetAcceptingShuttle(station);

        Assert.That(secondShuttle, Is.EqualTo(shuttle));
        Assert.That(SEntMan.GetComponent<TransformComponent>(second).GridUid, Is.EqualTo(shuttle));
        Assert.That(Arrivals.CountPassengers(shuttle), Is.EqualTo(2));
        Assert.That(SEntMan.GetComponent<TransformComponent>(first).GridUid, Is.EqualTo(shuttle));

        Assert.That(SEntMan.TryGetComponent<BuckleComponent>(first, out var firstBuckle), Is.True);
        Assert.That(SEntMan.TryGetComponent<BuckleComponent>(second, out var secondBuckle), Is.True);
        Assert.That(firstBuckle!.Buckled, Is.True);
        Assert.That(secondBuckle!.Buckled, Is.True);
        Assert.That(firstBuckle.BuckledTo, Is.Not.EqualTo(secondBuckle.BuckledTo));
    }

    [Test]
    public async Task SimultaneousLateJoinsShareOneShuttle()
    {
        var station = GetStation();
        EntityUid first = default;
        EntityUid second = default;

        await Server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male);
            var spawning = SEntMan.System<StationSpawningSystem>();
            first = spawning.SpawnPlayerCharacterOnStation(station, "Passenger", profile)!.Value;
            second = spawning.SpawnPlayerCharacterOnStation(station, "Passenger", profile)!.Value;
        });

        var (shuttle, _) = await GetAcceptingShuttle(station);
        Assert.That(SEntMan.GetComponent<TransformComponent>(first).GridUid, Is.EqualTo(shuttle));
        Assert.That(SEntMan.GetComponent<TransformComponent>(second).GridUid, Is.EqualTo(shuttle));
        Assert.That(Arrivals.CountPassengers(shuttle), Is.EqualTo(2));
    }

    [Test]
    public async Task LateJoinDuringFlightUsesExistingShuttle()
    {
        var station = GetStation();
        var first = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        Assert.That(comp.State, Is.EqualTo(ArrivalsShuttleState.InFlight));

        var second = await SpawnLateJoin(station);
        var (secondShuttle, secondComp) = await GetAcceptingShuttle(station);

        Assert.That(secondShuttle, Is.EqualTo(shuttle));
        Assert.That(secondComp.State, Is.EqualTo(ArrivalsShuttleState.InFlight));
        Assert.That(SEntMan.GetComponent<TransformComponent>(first).GridUid, Is.EqualTo(shuttle));
        Assert.That(SEntMan.GetComponent<TransformComponent>(second).GridUid, Is.EqualTo(shuttle));
    }

    [Test]
    public async Task EmptyDockedShuttleStartsDepartureTimer()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        await SetDocked(shuttle, comp);
        Assert.That(comp.DepartureTime, Is.EqualTo(TimeSpan.Zero));

        await MoveToStation(mob, station);
        await RunTicksSync(3);

        Assert.That(comp.State, Is.EqualTo(ArrivalsShuttleState.Docked));
        Assert.That(comp.DepartureTime, Is.Not.EqualTo(TimeSpan.Zero));
        Assert.That(Arrivals.CountPassengers(shuttle), Is.Zero);
    }

    [Test]
    public async Task LateJoinWhileDockedCancelsDeparture()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        await SetDocked(shuttle, comp);
        await MoveToStation(mob, station);
        await RunTicksSync(3);
        Assert.That(comp.DepartureTime, Is.Not.EqualTo(TimeSpan.Zero));

        var replacement = await SpawnLateJoin(station);

        Assert.That(comp.State, Is.EqualTo(ArrivalsShuttleState.Docked));
        Assert.That(comp.DepartureTime, Is.EqualTo(TimeSpan.Zero));
        Assert.That(SEntMan.GetComponent<TransformComponent>(replacement).GridUid, Is.EqualTo(shuttle));
    }

    [Test]
    public async Task LateJoinAfterDepartureCreatesNewShuttle()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (oldShuttle, oldComp) = await GetAcceptingShuttle(station);

        await SetDocked(oldShuttle, oldComp);
        await MoveToStation(mob, station);
        await RunTicksSync(2);

        var started = false;
        await Server.WaitPost(() => started = Arrivals.StartDeparture(oldShuttle, oldComp));
        Assert.That(started, Is.True);
        Assert.That(oldComp.State, Is.EqualTo(ArrivalsShuttleState.Departing));

        var newMob = await SpawnLateJoin(station);
        var (newShuttle, newComp) = await GetAcceptingShuttle(station);

        Assert.That(newShuttle, Is.Not.EqualTo(oldShuttle));
        Assert.That(newComp.State, Is.EqualTo(ArrivalsShuttleState.InFlight));
        Assert.That(SEntMan.GetComponent<TransformComponent>(newMob).GridUid, Is.EqualTo(newShuttle));
        Assert.That(SEntMan.EntityExists(oldShuttle), Is.True);
    }

    [Test]
    public async Task DepartingShuttleIsDeletedAfterReturn()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        await SetDocked(shuttle, comp);
        await MoveToStation(mob, station);
        await RunTicksSync(2);

        var started = false;
        await Server.WaitPost(() =>
        {
            started = Arrivals.StartDeparture(shuttle, comp);
            Arrivals.HandleFtlCompleted(shuttle, comp);
        });
        Assert.That(started, Is.True);
        await RunTicksSync(3);

        Assert.That(SEntMan.Deleted(shuttle), Is.True);
        Assert.That(comp.State, Is.EqualTo(ArrivalsShuttleState.Departing));
    }

    [Test]
    public async Task RepeatedShuttleKeepsWallAnnouncer()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(VGCCVars.ArrivalsStartupTime, 10f);
            Server.CfgMan.SetCVar(VGCCVars.ArrivalsTravelTime, 10f);
        });

        var station = GetStation();
        var firstMob = await SpawnLateJoin(station);
        var (oldShuttle, oldComp) = await GetAcceptingShuttle(station);

        await SetDocked(oldShuttle, oldComp);
        await MoveToStation(firstMob, station);
        await RunTicksSync(2);

        var oldStarted = false;
        await Server.WaitPost(() => oldStarted = Arrivals.StartDeparture(oldShuttle, oldComp));
        Assert.That(oldStarted, Is.True);

        var secondMob = await SpawnLateJoin(station);
        var (newShuttle, newComp) = await GetAcceptingShuttle(station);
        Assert.That(newShuttle, Is.Not.EqualTo(oldShuttle));
        Assert.That(SEntMan.GetComponent<TransformComponent>(secondMob).GridUid, Is.EqualTo(newShuttle));

        // Simulate the new announcer not having been cached yet when the player's client is ready.
        await Server.WaitPost(() =>
        {
            newComp.Announcer = null;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male);
            var ev = new PlayerSpawnCompleteEvent(
                secondMob,
                ServerSession!,
                "Passenger",
                true,
                true,
                1,
                station,
                profile);
            Arrivals.OnPlayerSpawnComplete(ev);
            Arrivals.MarkClientReady(secondMob, ServerSession!);
        });

        await RunTicksSync(1);
        await Server.WaitPost(() =>
            Arrivals.OnClientAck(ServerSession!, new GameTick(SGameTiming.CurTick.Value + 10)));
        await RunTicksSync(1);

        Assert.That(Arrivals.LastAnnouncementSource, Is.EqualTo(newComp.Announcer));

        await Server.WaitPost(() => Arrivals.HandleFtlCompleted(oldShuttle, oldComp));
        await RunTicksSync(2);
        Assert.That(SEntMan.Deleted(oldShuttle), Is.True);

        Assert.That(newComp.Announcer, Is.Not.Null);
        Assert.That(SEntMan.HasComponent<ArrivalsAnnouncerComponent>(newComp.Announcer!.Value), Is.True);
        Assert.That(SEntMan.HasComponent<TTSComponent>(newComp.Announcer!.Value), Is.True);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(newComp.Announcer!.Value).EntityLifeStage,
            Is.EqualTo(EntityLifeStage.MapInitialized));
        Assert.That(SEntMan.GetComponent<TransformComponent>(newComp.Announcer!.Value).GridUid,
            Is.EqualTo(newShuttle));
        await Server.WaitPost(() => Arrivals.SetDocked(newShuttle, newComp, SGameTiming.CurTime));
        Assert.That(Arrivals.LastAnnouncementSource, Is.EqualTo(newComp.Announcer));
    }

    [Test]
    public async Task DepartureLeavesPassengersAtWorldCoordinates()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        await SetDocked(shuttle, comp);

        var transform = SEntMan.System<SharedTransformSystem>();
        var before = transform.GetMapCoordinates(mob);

        var started = false;
        await Server.WaitPost(() => started = Arrivals.StartDeparture(shuttle, comp));
        Assert.That(started, Is.True);

        var after = transform.GetMapCoordinates(mob);
        Assert.That(after.MapId, Is.EqualTo(before.MapId));
        Assert.That((after.Position - before.Position).Length(), Is.LessThan(0.01f));
        Assert.That(SEntMan.HasComponent<ArrivalsPassengerComponent>(mob), Is.False);
        Assert.That(SEntMan.TryGetComponent<BuckleComponent>(mob, out var buckle), Is.True);
        Assert.That(buckle!.Buckled, Is.False);
        Assert.That(SEntMan.GetComponent<TransformComponent>(mob).GridUid, Is.Not.EqualTo(shuttle),
            $"parent={SEntMan.GetComponent<TransformComponent>(mob).ParentUid} grid={SEntMan.GetComponent<TransformComponent>(mob).GridUid}");

        await Server.WaitPost(() => Arrivals.HandleFtlCompleted(shuttle, comp));
        await RunTicksSync(2);

        Assert.That(SEntMan.Deleted(shuttle), Is.True);
        Assert.That(SEntMan.EntityExists(mob), Is.True);
    }

    [Test]
    public async Task TwoStationsGetIndependentShuttles()
    {
        var firstStation = GetStation();
        var firstMob = await SpawnLateJoin(firstStation);
        var (firstShuttle, firstComp) = await GetAcceptingShuttle(firstStation);

        EntityUid secondStation = default;
        await Server.WaitPost(() =>
        {
            var mapId = SEntMan.GetComponent<TransformComponent>(GetStationGrid(firstStation)).MapID;
            secondStation = SEntMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            var secondGrid = SEntMan.System<SharedMapSystem>().CreateGridEntity(mapId);
            SEntMan.System<ServerStationSystem>().AddGridToStation(secondStation, secondGrid.Owner);
        });

        EntityUid secondMob = default;
        await Server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male);
            secondMob = SEntMan.System<StationSpawningSystem>()
                .SpawnPlayerCharacterOnStation(secondStation, "Passenger", profile)!.Value;
        });

        var (secondShuttle, secondComp) = await GetAcceptingShuttle(secondStation);

        Assert.That(firstComp.Station, Is.EqualTo(firstStation));
        Assert.That(secondComp.Station, Is.EqualTo(secondStation));
        Assert.That(secondShuttle, Is.Not.EqualTo(firstShuttle));
        Assert.That(SEntMan.GetComponent<TransformComponent>(firstMob).GridUid, Is.EqualTo(firstShuttle));
        Assert.That(SEntMan.GetComponent<TransformComponent>(secondMob).GridUid, Is.EqualTo(secondShuttle));
    }

    [Test]
    public async Task RoundRestartCleansUpShuttles()
    {
        var station = GetStation();
        await SpawnLateJoin(station);
        var (shuttle, _) = await GetAcceptingShuttle(station);

        await Server.WaitPost(() =>
            SEntMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent()));

        await RunTicksSync(3);

        Assert.That(SEntMan.Deleted(shuttle), Is.True);
        Assert.That(SEntMan.Count<ArrivalsShuttleComponent>(), Is.Zero);
    }


    [Test]
    public async Task ShuttleStartsWithPowerAndBoltedClosedAirlocks()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(VGCCVars.ArrivalsStartupTime, 10f);
            Server.CfgMan.SetCVar(VGCCVars.ArrivalsTravelTime, 10f);
        });

        var station = GetStation();
        await SpawnLateJoin(station);
        var (shuttle, _) = await GetAcceptingShuttle(station);

        await RunSeconds(1f);

        var apuFound = false;
        var apuQuery = SEntMan.EntityQueryEnumerator<PowerSupplierComponent, TransformComponent>();
        while (apuQuery.MoveNext(out _, out var supplier, out var xform))
        {
            if (xform.GridUid != shuttle)
                continue;

            apuFound = true;
            Assert.That(supplier.SupplyRampRate, Is.GreaterThanOrEqualTo(supplier.MaxSupply));
            Assert.That(supplier.SupplyRampTolerance, Is.GreaterThanOrEqualTo(supplier.MaxSupply));
        }

        Assert.That(apuFound, Is.True, "The arrivals shuttle should have a power supplier.");

        var airlockFound = false;
        var airlockQuery = SEntMan.EntityQueryEnumerator<AirlockComponent, TransformComponent>();
        while (airlockQuery.MoveNext(out _, out var airlock, out var xform))
        {
            if (xform.GridUid != shuttle)
                continue;

            airlockFound = true;
            Assert.That(airlock.Powered, Is.True, "Shuttle airlocks should be powered immediately.");
        }

        Assert.That(airlockFound, Is.True, "The arrivals shuttle should have airlocks.");

        var docks = SEntMan.System<DockingSystem>().GetDocks(shuttle);
        Assert.That(docks, Is.Not.Empty);
        foreach (var dock in docks)
        {
            Assert.That(SEntMan.TryGetComponent<DoorComponent>(dock, out var door), Is.True);
            Assert.That(door!.State, Is.EqualTo(DoorState.Closed));

            Assert.That(SEntMan.TryGetComponent<DoorBoltComponent>(dock, out var bolt), Is.True);
            Assert.That(bolt!.BoltsDown, Is.True, "Shuttle airlocks should be bolted while in bluespace.");
        }
    }

    [Test]
    public async Task ExcessPassengersFallBackWhenAllSeatsAreTaken()
    {
        var station = GetStation();
        var passengers = new List<EntityUid>();

        for (var i = 0; i < 17; i++)
            passengers.Add(await SpawnLateJoin(station));

        var (shuttle, _) = await GetAcceptingShuttle(station);
        var extra = passengers[^1];

        Assert.That(Arrivals.CountPassengers(shuttle), Is.EqualTo(17));
        Assert.That(SEntMan.GetComponent<TransformComponent>(extra).GridUid, Is.EqualTo(shuttle));
        Assert.That(SEntMan.TryGetComponent<BuckleComponent>(extra, out var buckle), Is.True);
        Assert.That(buckle!.Buckled, Is.False, "The extra passenger should use the fallback spawn point.");
    }

    [Test]
    public void WelcomeLocalizationFormatsAllArguments()
    {
        var loc = Server.ResolveDependency<ILocalizationManager>();
        var text = loc.GetString(
            "vg-arrivals-announce-welcome",
            ("name", "Test Passenger"),
            ("job", "Passenger"),
            ("station", "Test Station"),
            ("eta", 15));

        Assert.That(text, Does.Contain("Test Passenger"));
        Assert.That(text, Does.Contain("Passenger"));
        Assert.That(text, Does.Contain("Test Station"));
        Assert.That(text, Does.Contain("15"));
        Assert.That(text, Does.Not.Contain("$name"));
        Assert.That(text, Does.Not.Contain("$job"));
        Assert.That(text, Does.Not.Contain("$station"));
        Assert.That(text, Does.Not.Contain("$eta"));
    }

    [Test]
    public async Task WelcomeUsesWallAnnouncerAsSource()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        await Server.WaitPost(() =>
        {
            comp.Announcer = null;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male);
            var ev = new PlayerSpawnCompleteEvent(
                mob,
                ServerSession!,
                "Passenger",
                true,
                true,
                1,
                station,
                profile);
            Arrivals.OnPlayerSpawnComplete(ev);

            Arrivals.MarkClientReady(mob, ServerSession!);
        });

        await RunTicksSync(1);

        await Server.WaitPost(() =>
            Arrivals.OnClientAck(ServerSession!, new GameTick(SGameTiming.CurTick.Value + 10)));

        await RunTicksSync(1);

        Assert.That(Arrivals.LastAnnouncementSource, Is.Not.Null);
        Assert.That(comp.Announcer, Is.EqualTo(Arrivals.LastAnnouncementSource));
        Assert.That(SEntMan.HasComponent<ArrivalsAnnouncerComponent>(Arrivals.LastAnnouncementSource!.Value), Is.True);
        Assert.That(SEntMan.GetComponent<TransformComponent>(Arrivals.LastAnnouncementSource!.Value).GridUid,
            Is.EqualTo(shuttle));
    }

    [Test]
    public async Task CopiedShuttleMapLoadsAndHasSpawnPointsAndAnnouncer()
    {
        await Server.WaitPost(() =>
            Server.CfgMan.SetCVar(VGCCVars.ArrivalsShuttlePath, "/Maps/_VanGuard/Shuttles/NT - Arrivals.yml"));

        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        Assert.That(SEntMan.GetComponent<TransformComponent>(mob).GridUid, Is.EqualTo(shuttle));
        Assert.That(SEntMan.HasComponent<ShuttleComponent>(shuttle), Is.True);
        Assert.That(SEntMan.HasComponent<MapGridComponent>(shuttle), Is.True);

        var spawnPoints = 0;
        var spawnQuery = SEntMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (spawnQuery.MoveNext(out _, out var spawnPoint, out var xform))
        {
            if (xform.GridUid == shuttle && spawnPoint.SpawnType == SpawnPointType.LateJoin)
                spawnPoints++;
        }

        Assert.That(spawnPoints, Is.GreaterThanOrEqualTo(4),
            "The arrivals map should provide late-join spawn points.");

        var seatCount = 0;
        var seatQuery = SEntMan.EntityQueryEnumerator<ArrivalsShuttleSeatComponent, TransformComponent>();
        while (seatQuery.MoveNext(out _, out _, out var seatXform))
        {
            if (seatXform.GridUid == shuttle)
                seatCount++;
        }

        Assert.That(seatCount, Is.EqualTo(16),
            "Only the central passenger block should be marked as arrival seats.");

        Assert.That(comp.Announcer, Is.Not.Null);
        Assert.That(SEntMan.HasComponent<TTSComponent>(comp.Announcer!.Value), Is.True,
            "The on-board announcer should use the TTS component.");
    }

    [Test]
    public async Task FlightTimeoutEvacuatesPassengersAndStopsAccepting()
    {
        var station = GetStation();
        var mob = await SpawnLateJoin(station);
        var (shuttle, comp) = await GetAcceptingShuttle(station);

        await Server.WaitPost(() =>
        {
            comp.SpawnTime = SGameTiming.CurTime - TimeSpan.FromSeconds(
                Server.CfgMan.GetCVar(VGCCVars.ArrivalsMaxFlightTime) + 1f);
            comp.NextDepartureAttempt = TimeSpan.Zero;
            Arrivals.ProcessInFlight(shuttle, comp, SGameTiming.CurTime);
        });

        Assert.That(comp.State, Is.EqualTo(ArrivalsShuttleState.Departing));
        Assert.That(Arrivals.CountPassengers(shuttle), Is.Zero);
        Assert.That(SEntMan.GetComponent<TransformComponent>(mob).GridUid, Is.Not.EqualTo(shuttle));

        var query = SEntMan.EntityQueryEnumerator<ArrivalsStationComponent>();
        Assert.That(query.MoveNext(out _, out var stationComp), Is.True);
        Assert.That(stationComp, Is.Not.Null);
        Assert.That(stationComp!.ActiveShuttle, Is.Null);
    }

    [Test]
    public async Task UpstreamArrivalsStaysDisabledWhileCustomArrivalsIsEnabled()
    {
        Assert.That(Server.System<ServerArrivalsSystem>().Enabled, Is.False);

        // Even re-enabling the upstream CVar at runtime must not switch the old rolling shuttle back on
        // while the custom system is enabled.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.ArrivalsShuttles, true));
        await RunTicksSync(2);

        Assert.That(Server.System<ServerArrivalsSystem>().Enabled, Is.False);
    }

}
