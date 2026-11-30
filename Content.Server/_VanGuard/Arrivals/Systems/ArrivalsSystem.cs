using System.Linq;
using System.Numerics;
using Content.Server.Antag;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server._VanGuard.Arrivals.Components;
using Content.Shared.Antag;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared._VanGuard.Arrivals;
using Content.Shared._VanGuard.CCVars;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Damage.Components;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Parallax;
using Content.Shared.Roles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Spawners.Components;
using Content.Shared.Spawners.EntitySystems;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Content.Shared.Tiles;
using Robust.Server.Audio;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using ArrivalsShuttleComponent = Content.Server._VanGuard.Arrivals.Components.ArrivalsShuttleComponent;

namespace Content.Server._VanGuard.Arrivals.Systems;

/// <summary>
/// Late-arrivals shuttle.
/// Every station owns at most one shuttle that is accepting passengers. Late-joining players spawn
/// directly on that shuttle, the shuttle flies to the station, docks, and returns to bluespace once empty.
/// Shuttles that have already started departing are no longer referenced by the station and a new shuttle
/// may be created for the next late join.
/// </summary>
public sealed partial class ArrivalsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private IServerGameStateManager _gameState = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private StationSpawningSystem _stationSpawning = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly SoundPathSpecifier AnnouncementSound =
        new("/Audio/Announcements/announce.ogg")
        {
            Params = AudioParams.Default.WithVolume(-5f),
        };

    private const float StagingBuffer = 10f;

    /// <summary>
    /// Source entity used by the most recent arrivals announcement. Intended for diagnostics/tests.
    /// </summary>
    internal EntityUid? LastAnnouncementSource;

    private readonly Dictionary<EntityUid, PendingWelcome> _pendingWelcomes = new();
    private readonly HashSet<EntityUid> _clientReady = new();

    private EntityUid? _stagingMap;
    private MapId _stagingMapId;
    private float _stagingOffset;
    private bool _roundEnding;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawningEvent>(
            OnPlayerSpawning,
            before: new[] { typeof(SpawnPointSystem) });

        SubscribeLocalEvent<ArrivalsShuttleComponent, FTLCompletedEvent>(OnShuttleFtlCompleted);
        SubscribeLocalEvent<ArrivalsShuttleComponent, FTLStartedEvent>(OnShuttleFtlStarted);
        SubscribeLocalEvent<ArrivalsShuttleComponent, ComponentShutdown>(OnShuttleShutdown);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<DockEvent>(OnDock);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeNetworkEvent<ArrivalsClientReadyEvent>(OnClientReady);
        _gameState.ClientAck += OnClientAck;
    }

    public override void Shutdown()
    {
        _gameState.ClientAck -= OnClientAck;
        base.Shutdown();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;

        FinalizePassengersThatLeft();
        RefreshAnnouncers();
        ProcessPendingWelcomes();

        var query = EntityQueryEnumerator<ArrivalsShuttleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (!Exists(comp.Station) || !HasComp<StationDataComponent>(comp.Station))
            {
                // The station disappeared (round end, admin action, map change). Do not leave players
                // stranded on a shuttle that can never deliver them.
                if (TryDetachEveryone(uid))
                    CleanupShuttle(uid, comp, force: true);
                continue;
            }

            switch (comp.State)
            {
                case ArrivalsShuttleState.InFlight:
                    ProcessInFlight(uid, comp, curTime);
                    break;
                case ArrivalsShuttleState.Docked:
                    ProcessDocked(uid, comp, curTime);
                    break;
                case ArrivalsShuttleState.Departing:
                    ProcessDeparting(uid, comp, curTime);
                    break;
            }
        }
    }

    #region Spawning

    private void OnPlayerSpawning(PlayerSpawningEvent ev)
    {
        if (!_cfg.GetCVar(VGCCVars.ArrivalsEnabled) ||
            ev.SpawnResult != null ||
            _ticker.RunLevel != GameRunLevel.InRound ||
            ev.Station is not { } station ||
            !HasComp<StationArrivalsComponent>(station))
        {
            return;
        }

        try
        {
            if (!TrySpawnPassenger(ev, station))
                Log.Warning($"arrivals: could not spawn late join on a shuttle for {ToPrettyString(station)}; falling back to the station spawner.");
        }
        catch (Exception e)
        {
            Log.Error($"arrivals: exception while spawning a late join for {ToPrettyString(station)}: {e}");
            ev.SpawnResult = null;
        }
    }

    private bool TrySpawnPassenger(PlayerSpawningEvent ev, EntityUid station)
    {
        var shuttle = GetOrCreateShuttle(station);
        if (shuttle is not { } shuttleUid)
            return false;

        if (!TryComp<ArrivalsShuttleComponent>(shuttleUid, out var comp) ||
            !comp.AcceptsPassengers)
        {
            return false;
        }

        var seat = FindFreePassengerSeat(shuttleUid);
        var spawnCoordinates = seat is { } seatUid
            ? Transform(seatUid).Coordinates
            : FindShuttleSpawnCoordinates(shuttleUid);

        if (spawnCoordinates is not { } coordinates)
            return false;

        var mob = _stationSpawning.SpawnPlayerMob(
            coordinates,
            ev.Job,
            ev.HumanoidCharacterProfile,
            station);

        if (mob == EntityUid.Invalid || TerminatingOrDeleted(mob))
            return false;

        ev.SpawnResult = mob;

        EnsureComp<PendingClockInComponent>(mob);
        EnsureComp<AutoOrientComponent>(mob);

        var passenger = EnsureComp<ArrivalsPassengerComponent>(mob);
        passenger.Shuttle = shuttleUid;
        passenger.BoardedAt = _timing.CurTime;

        if (!HasComp<FTLSmashImmuneComponent>(mob))
        {
            EnsureComp<FTLSmashImmuneComponent>(mob);
            passenger.GaveFtlImmunity = true;
        }

        if (_cfg.GetCVar(CCVars.GodmodeArrivals) && !HasComp<GodmodeComponent>(mob))
        {
            EnsureComp<GodmodeComponent>(mob);
            passenger.GaveGodmode = true;
        }

        if (comp.State == ArrivalsShuttleState.Docked && comp.DepartureTime != TimeSpan.Zero)
        {
            // A new passenger keeps the shuttle at the station.
            CancelDepartureTimer(shuttleUid, comp);
        }

        // The welcome announcement is emitted from PlayerSpawnCompleteEvent, after the player
        // session has been attached to the mob. Emitting it here would produce no TTS recipients.
        if (seat is { } preferredSeat && TryBucklePassenger(mob, shuttleUid, preferredSeat))
            return true;

        if (TryBucklePassenger(mob, shuttleUid))
            return true;

        if (FindShuttleSpawnCoordinates(shuttleUid) is { } fallback)
        {
            _transform.SetCoordinates(mob, fallback);
            Log.Warning($"Arrivals: no free passenger seat on shuttle {ToPrettyString(shuttleUid)}; spawned {ToPrettyString(mob)} at a fallback point.");
        }
        else
        {
            Log.Warning($"Arrivals: no free passenger seat or fallback point on shuttle {ToPrettyString(shuttleUid)}.");
        }

        return true;
    }

    internal void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (!ev.LateJoin ||
            !TryComp<ArrivalsPassengerComponent>(ev.Mob, out var passenger) ||
            passenger.Welcomed ||
            !TryComp<ArrivalsShuttleComponent>(passenger.Shuttle, out var comp) ||
            Transform(ev.Mob).GridUid != passenger.Shuttle)
        {
            return;
        }

        // The spawn event runs before the client has attached to the new mob, so the client cannot yet
        // resolve the announcer as a speech source. Defer the first welcome until the client confirms
        // local player attachment.
        var jobName = ev.JobId is { } jobId && ProtoMan.TryIndex<JobPrototype>(jobId, out var job)
            ? job.LocalizedName
            : Loc.GetString("job-name-unknown");

        var pending = new PendingWelcome(ev.Profile.Name, jobName);
        if (_clientReady.Contains(ev.Mob))
        {
            pending.Session = ev.Player;
            pending.RequiredAck = new GameTick(_timing.CurTick.Value + 1);
        }

        _pendingWelcomes[ev.Mob] = pending;
    }

    private void OnClientReady(ArrivalsClientReadyEvent ev, EntitySessionEventArgs args)
    {
        if (!TryGetEntity(ev.Mob, out var mob) ||
            args.SenderSession.AttachedEntity != mob.Value)
        {
            return;
        }

        MarkClientReady(mob.Value, args.SenderSession);

        if (TryComp<ArrivalsPassengerComponent>(mob.Value, out var passenger) &&
            TryComp<ArrivalsShuttleComponent>(passenger.Shuttle, out var comp) &&
            comp.Announcer is { } announcer)
        {
            _pvsOverride.AddSessionOverride(announcer, args.SenderSession);
        }
    }

    internal void MarkClientReady(EntityUid mob, ICommonSession session)
    {
        _clientReady.Add(mob);

        if (_pendingWelcomes.TryGetValue(mob, out var pending))
        {
            pending.Session = session;
            pending.RequiredAck = new GameTick(_timing.CurTick.Value + 1);
        }
    }

    internal void OnClientAck(ICommonSession session, GameTick ackedTick)
    {
        if (_pendingWelcomes.Count == 0)
            return;

        foreach (var pending in _pendingWelcomes.Values)
        {
            if ((pending.Session == null || pending.Session == session) &&
                ackedTick > pending.LastAck)
            {
                pending.LastAck = ackedTick;
            }
        }
    }

    private void ProcessPendingWelcomes()
    {
        if (_pendingWelcomes.Count == 0)
            return;

        List<EntityUid>? completed = null;

        foreach (var (mob, pending) in _pendingWelcomes)
        {
            if (TerminatingOrDeleted(mob))
            {
                completed ??= new List<EntityUid>();
                completed.Add(mob);
                continue;
            }

            if (!_clientReady.Contains(mob))
                continue;

            // The client has attached to this mob, so it has the shuttle and announcer in its PVS.
            if (!TryComp<ArrivalsPassengerComponent>(mob, out var passenger) ||
                passenger.Welcomed ||
                Transform(mob).GridUid != passenger.Shuttle ||
                !TryComp<ArrivalsShuttleComponent>(passenger.Shuttle, out var comp))
            {
                completed ??= new List<EntityUid>();
                completed.Add(mob);
                continue;
            }

            // Do not send the first welcome through the no-announcer fallback. If the grid is still
            // finishing initialization, keep the welcome pending until RefreshAnnouncers resolves it.
            if (FindAnnouncer(passenger.Shuttle) is not { } announcer ||
                !HasComp<ArrivalsAnnouncerComponent>(announcer))
            {
                continue;
            }

            // Wait until the client acknowledges a game state sent after the PVS override was added.
            // This guarantees the client has the announcer before the chat/TTS packet arrives.
            if (pending.LastAck < pending.RequiredAck)
                continue;

            comp.Announcer = announcer;
            passenger.Welcomed = true;

            if (comp.Announcer is { } speaker &&
                TryComp<ActorComponent>(mob, out var actor) &&
                actor.PlayerSession is { } session)
            {
                _pvsOverride.AddSessionOverride(speaker, session);
            }

            AnnounceWelcome(passenger.Shuttle, comp, pending.Name, pending.Job);

            completed ??= new List<EntityUid>();
            completed.Add(mob);
        }

        if (completed == null)
            return;

        foreach (var mob in completed)
        {
            _pendingWelcomes.Remove(mob);
            _clientReady.Remove(mob);
        }
    }

    private sealed class PendingWelcome(string name, string job)
    {
        public readonly string Name = name;
        public readonly string Job = job;
        public ICommonSession? Session;
        public GameTick RequiredAck;
        public GameTick LastAck;
    }

    internal EntityUid? GetOrCreateShuttle(EntityUid station)
    {
        if (!_cfg.GetCVar(VGCCVars.ArrivalsEnabled))
            return null;

        if (TryGetAcceptingShuttle(station, out var existing, out _))
            return existing;

        var targetGrid = _station.GetLargestGrid(station);
        if (targetGrid is not { } grid)
        {
            Log.Error($"arrivals: station {ToPrettyString(station)} has no grid to fly to.");
            return null;
        }

        return CreateShuttle(station, grid);
    }

    private EntityUid? FindFreePassengerSeat(EntityUid shuttle)
    {
        var seats = new List<EntityUid>();
        var query = EntityQueryEnumerator<ArrivalsShuttleSeatComponent, StrapComponent, TransformComponent>();

        while (query.MoveNext(out var seat, out _, out var strap, out var xform))
        {
            if (xform.GridUid == shuttle &&
                strap.Enabled &&
                strap.BuckledEntities.Count == 0)
            {
                seats.Add(seat);
            }
        }

        if (seats.Count == 0)
            return null;

        _random.Shuffle(seats);
        return seats[0];
    }

    private bool TryBucklePassenger(EntityUid mob, EntityUid shuttle, EntityUid? preferredSeat = null)
    {
        var seats = new List<EntityUid>();
        var query = EntityQueryEnumerator<ArrivalsShuttleSeatComponent, StrapComponent, TransformComponent>();

        while (query.MoveNext(out var seat, out _, out var strap, out var xform))
        {
            if (xform.GridUid == shuttle &&
                strap.Enabled &&
                strap.BuckledEntities.Count == 0)
            {
                seats.Add(seat);
            }
        }

        if (seats.Count == 0)
            return false;

        _random.Shuffle(seats);

        if (preferredSeat is { } preferred && seats.Remove(preferred))
            seats.Insert(0, preferred);

        foreach (var seat in seats)
        {
            _transform.SetCoordinates(mob, Transform(seat).Coordinates);

            if (_buckle.TryBuckle(mob, mob, seat, popup: false))
                return true;
        }

        return false;
    }

    internal bool TryGetAcceptingShuttle(
        EntityUid station,
        out EntityUid shuttle,
        out ArrivalsShuttleComponent? comp)
    {
        shuttle = EntityUid.Invalid;
        comp = null;

        if (!Exists(station) || !HasComp<StationDataComponent>(station))
            return false;

        if (!TryComp<ArrivalsStationComponent>(station, out var stationComp))
            return false;

        if (stationComp.ActiveShuttle is not { } active)
            return false;

        if (!TryComp<ArrivalsShuttleComponent>(active, out var shuttleComp) ||
            shuttleComp.Station != station ||
            !shuttleComp.AcceptsPassengers ||
            TerminatingOrDeleted(active))
        {
            stationComp.ActiveShuttle = null;
            return false;
        }

        shuttle = active;
        comp = shuttleComp;
        return true;
    }

    internal EntityUid? CreateShuttle(EntityUid station, EntityUid targetGrid)
    {
        if (!EnsureStagingMap(out var mapId))
            return null;

        var path = new ResPath(_cfg.GetCVar(VGCCVars.ArrivalsShuttlePath));
        if (!_loader.TryLoadGrid(mapId, path, out var grid, offset: new Vector2(_stagingOffset, 0f)))
        {
            Log.Error($"arrivals: failed to load arrivals shuttle grid '{path}'.");
            return null;
        }

        var shuttle = grid.Value.Owner;
        _stagingOffset += grid.Value.Comp.LocalAABB.Width + StagingBuffer;

        try
        {
            var comp = SetupShuttleGrid(shuttle, station);
            var stationComp = EnsureComp<ArrivalsStationComponent>(station);
            stationComp.ActiveShuttle = shuttle;

            if (!StartFlight(shuttle, comp, targetGrid))
            {
                stationComp.ActiveShuttle = null;
                QueueDel(shuttle);
                return null;
            }
        }
        catch (Exception e)
        {
            Log.Error($"arrivals: failed to prepare shuttle {ToPrettyString(shuttle)}: {e}");
            if (TryComp<ArrivalsStationComponent>(station, out var stationComp))
                stationComp.ActiveShuttle = null;
            QueueDel(shuttle);
            return null;
        }

        Log.Info($"arrivals: created shuttle {ToPrettyString(shuttle)} for {ToPrettyString(station)}.");
        return shuttle;
    }

    internal ArrivalsShuttleComponent SetupShuttleGrid(EntityUid grid, EntityUid station)
    {
        EnsureComp<ProtectedGridComponent>(grid);
        EnsureComp<PreventPilotComponent>(grid);
        EnsureComp<FTLSmashImmuneComponent>(grid);

        var comp = EnsureComp<ArrivalsShuttleComponent>(grid);
        comp.Station = station;
        comp.State = ArrivalsShuttleState.InFlight;
        comp.SpawnTime = _timing.CurTime;
        comp.StagingCoordinates = Transform(grid).Coordinates;
        comp.Announcer = FindAnnouncer(grid);

        if (comp.Announcer == null)
            Log.Warning($"arrivals: shuttle {ToPrettyString(grid)} has no announcement intercom; using chat fallback.");

        return comp;
    }

    private bool StartFlight(
        EntityUid shuttle,
        ArrivalsShuttleComponent comp,
        EntityUid targetGrid)
    {
        if (!TryComp<ShuttleComponent>(shuttle, out var shuttleComp))
        {
            Log.Error($"arrivals: shuttle {ToPrettyString(shuttle)} has no ShuttleComponent.");
            return false;
        }

        _shuttle.FTLToDock(
            shuttle,
            shuttleComp,
            targetGrid,
            startupTime: _cfg.GetCVar(VGCCVars.ArrivalsStartupTime),
            hyperspaceTime: _cfg.GetCVar(VGCCVars.ArrivalsTravelTime),
            priorityTag: "DockArrivals");

        if (!HasComp<FTLComponent>(shuttle))
        {
            Log.Error($"arrivals: shuttle {ToPrettyString(shuttle)} failed to enter FTL.");
            return false;
        }

        comp.State = ArrivalsShuttleState.InFlight;
        comp.NextDockAttempt = _timing.CurTime + DockRetry;
        return true;
    }

    private EntityCoordinates? FindShuttleSpawnCoordinates(EntityUid shuttle)
    {
        var points = new List<EntityCoordinates>();

        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out _, out var spawnPoint, out var xform))
        {
            if (spawnPoint.SpawnType == SpawnPointType.LateJoin && xform.GridUid == shuttle)
                points.Add(xform.Coordinates);
        }

        if (points.Count > 0)
            return _random.Pick(points);

        if (TryComp<MapGridComponent>(shuttle, out var grid))
            return new EntityCoordinates(shuttle, grid.LocalAABB.Center);

        return null;
    }

    #endregion

    #region Shuttle lifecycle

    internal void ProcessInFlight(EntityUid uid, ArrivalsShuttleComponent comp, TimeSpan curTime)
    {
        if (comp.State != ArrivalsShuttleState.InFlight)
            return;

        EnsureDockBolts(uid);

        if (IsDockedToStation(uid, comp.Station))
        {
            SetDocked(uid, comp, curTime);
            return;
        }

        var maxFlightTime = TimeSpan.FromSeconds(_cfg.GetCVar(VGCCVars.ArrivalsMaxFlightTime));
        if (comp.SpawnTime + maxFlightTime <= curTime)
        {
            if (curTime >= comp.NextDepartureAttempt)
                AbortFlight(uid, comp);

            return;
        }

        if (HasComp<FTLComponent>(uid) || curTime < comp.NextDockAttempt)
            return;

        TryDock(uid, comp, curTime);
    }

    internal bool TryDock(EntityUid uid, ArrivalsShuttleComponent comp, TimeSpan curTime)
    {
        if (comp.State != ArrivalsShuttleState.InFlight)
            return false;

        if (_station.GetLargestGrid(comp.Station) is not { } targetGrid)
            return false;

        var config = _docking.GetDockingConfig(uid, targetGrid, "DockArrivals");
        if (config == null || config.Docks.Count == 0 || !config.Docks.Any(pair => IsArrivalsDock(pair.DockBUid)))
        {
            comp.NextDockAttempt = curTime + DockRetry;
            if (!comp.DockBlockedWarned)
            {
                comp.DockBlockedWarned = true;
                Announce(uid, comp, "vg-arrivals-announce-dock-blocked");
            }

            return false;
        }

        // Arrival puts the shuttle into FTL cooldown. Remove it so a retry can start immediately.
        RemComp<FTLComponent>(uid);

        if (!TryComp<ShuttleComponent>(uid, out var shuttleComp))
            return false;

        _shuttle.FTLToDock(
            uid,
            shuttleComp,
            targetGrid,
            startupTime: 1f,
            hyperspaceTime: 3f,
            priorityTag: "DockArrivals");

        comp.NextDockAttempt = curTime + DockRetry;
        comp.DockBlockedWarned = false;
        return HasComp<FTLComponent>(uid);
    }

    internal void SetDocked(EntityUid uid, ArrivalsShuttleComponent comp, TimeSpan curTime)
    {
        if (comp.State != ArrivalsShuttleState.InFlight)
            return;

        comp.State = ArrivalsShuttleState.Docked;
        comp.DockTime = curTime;
        comp.NextDockAttempt = TimeSpan.Zero;
        comp.DockBlockedWarned = false;

        if (!comp.ArrivalAnnounced)
        {
            comp.ArrivalAnnounced = true;
            Announce(uid, comp, "vg-arrivals-announce-arrived", ("station", Name(comp.Station)));
        }

        if (CountPassengers(uid) == 0)
            StartDepartureTimer(uid, comp, curTime);
    }

    internal void ProcessDocked(EntityUid uid, ArrivalsShuttleComponent comp, TimeSpan curTime)
    {
        if (comp.State != ArrivalsShuttleState.Docked)
            return;

        if (comp.DockTime == TimeSpan.Zero)
            comp.DockTime = curTime;

        var passengers = CountPassengers(uid);
        var maxDockTime = TimeSpan.FromSeconds(_cfg.GetCVar(VGCCVars.ArrivalsMaxDockTime));

        if (passengers > 0)
        {
            if (comp.DepartureTime != TimeSpan.Zero)
                CancelDepartureTimer(uid, comp);

            // Do not let an AFK passenger keep the shuttle docked forever.
            if (comp.DockTime + maxDockTime > curTime)
                return;

            if (curTime < comp.NextDepartureAttempt)
                return;

            if (!TryDetachEveryone(uid))
            {
                comp.NextDepartureAttempt = curTime + DockRetry;
                return;
            }

            Announce(uid, comp, "vg-arrivals-announce-forced-evac");
            if (!StartDeparture(uid, comp))
                comp.NextDepartureAttempt = curTime + DockRetry;
            return;
        }

        if (comp.DepartureTime == TimeSpan.Zero)
        {
            StartDepartureTimer(uid, comp, curTime);
            return;
        }

        if (curTime < comp.DepartureTime)
            return;

        if (!StartDeparture(uid, comp))
            comp.NextDepartureAttempt = curTime + DockRetry;
    }

    internal void StartDepartureTimer(EntityUid uid, ArrivalsShuttleComponent comp, TimeSpan curTime)
    {
        if (comp.State != ArrivalsShuttleState.Docked || comp.DepartureTime != TimeSpan.Zero)
            return;

        var delay = TimeSpan.FromSeconds(_cfg.GetCVar(VGCCVars.ArrivalsDepartureDelay));
        comp.DepartureTime = curTime + delay;
        comp.DepartureWarned = false;
        comp.NextDepartureAttempt = TimeSpan.Zero;

        if (!comp.DepartureWarned)
        {
            comp.DepartureWarned = true;
            Announce(uid, comp, "vg-arrivals-announce-departure-warning",
                ("seconds", (int)delay.TotalSeconds));
        }
    }

    internal void CancelDepartureTimer(EntityUid uid, ArrivalsShuttleComponent comp)
    {
        if (comp.DepartureTime == TimeSpan.Zero)
            return;

        comp.DepartureTime = TimeSpan.Zero;
        comp.NextDepartureAttempt = TimeSpan.Zero;

        if (comp.DepartureWarned)
        {
            comp.DepartureWarned = false;
            Announce(uid, comp, "vg-arrivals-announce-departure-cancelled");
        }
    }

    internal bool AbortFlight(EntityUid uid, ArrivalsShuttleComponent comp)
    {
        if (comp.State != ArrivalsShuttleState.InFlight)
            return false;

        if (!TryDetachEveryone(uid))
        {
            comp.NextDepartureAttempt = _timing.CurTime + DockRetry;
            return false;
        }

        comp.State = ArrivalsShuttleState.Departing;
        comp.DepartureTime = TimeSpan.Zero;
        comp.DepartureWarned = false;
        comp.NextDepartureAttempt = _timing.CurTime + TimeSpan.FromSeconds(
            _cfg.GetCVar(VGCCVars.ArrivalsStartupTime) +
            _cfg.GetCVar(VGCCVars.ArrivalsReturnTime) + 10f);

        ClearActiveShuttle(uid, comp.Station);
        Announce(uid, comp, "vg-arrivals-announce-abort");
        return TryStartReturnFtl(uid, comp);
    }

    internal bool StartDeparture(EntityUid uid, ArrivalsShuttleComponent comp)
    {
        if (comp.State != ArrivalsShuttleState.Docked)
            return false;

        if (!TryDetachEveryone(uid))
            return false;

        comp.State = ArrivalsShuttleState.Departing;
        comp.DepartureTime = TimeSpan.Zero;
        comp.DepartureWarned = false;
        comp.NextDepartureAttempt = _timing.CurTime + TimeSpan.FromSeconds(
            _cfg.GetCVar(VGCCVars.ArrivalsStartupTime) +
            _cfg.GetCVar(VGCCVars.ArrivalsReturnTime) + 10f);

        ClearActiveShuttle(uid, comp.Station);
        Announce(uid, comp, "vg-arrivals-announce-departing");

        return TryStartReturnFtl(uid, comp);
    }

    private bool TryStartReturnFtl(EntityUid uid, ArrivalsShuttleComponent comp)
    {
        // The arrival FTL leaves an FTLComponent in cooldown; remove it before starting the return trip.
        RemComp<FTLComponent>(uid);

        if (!TryComp<ShuttleComponent>(uid, out var shuttleComp))
            return false;

        var target = comp.StagingCoordinates is { } staging && staging.IsValid(EntityManager)
            ? staging
            : new EntityCoordinates(uid, Vector2.Zero);

        _shuttle.FTLToCoordinates(
            uid,
            shuttleComp,
            target,
            Angle.Zero,
            startupTime: _cfg.GetCVar(VGCCVars.ArrivalsStartupTime),
            hyperspaceTime: _cfg.GetCVar(VGCCVars.ArrivalsReturnTime));

        return HasComp<FTLComponent>(uid);
    }

    internal void ProcessDeparting(EntityUid uid, ArrivalsShuttleComponent comp, TimeSpan curTime)
    {
        if (comp.State != ArrivalsShuttleState.Departing)
            return;

        if (HasComp<FTLComponent>(uid))
            return;

        if (curTime < comp.NextDepartureAttempt)
            return;

        // The FTL completed event normally performs this cleanup. This is the fallback for a missed
        // event or an FTL that failed to start.
        if (TryComp<ShuttleComponent>(uid, out _) && comp.ReturnAttempts < 3)
        {
            comp.ReturnAttempts++;
            comp.NextDepartureAttempt = curTime + DockRetry;
            if (TryStartReturnFtl(uid, comp))
                return;
        }

        CleanupShuttle(uid, comp, force: !Exists(comp.Station));
    }

    private void OnShuttleFtlStarted(
        EntityUid uid,
        ArrivalsShuttleComponent comp,
        ref FTLStartedEvent args)
    {
        // LeaveNoFTLBehind in the shuttle FTL system may already have moved entities off the grid.
        // This is the safety net for any mob still parented below the grid when FTL starts.
        if (comp.State != ArrivalsShuttleState.Departing || args.FromMapUid is not { } fromMap)
            return;

        var toDump = new List<EntityUid>();
        FindDumpChildren(uid, toDump);

        foreach (var mob in toDump)
        {
            if (TerminatingOrDeleted(mob) || !TryComp(mob, out TransformComponent? xform))
                continue;

            try
            {
                var rotation = xform.LocalRotation;

                if (TryComp<BuckleComponent>(mob, out var buckle) && buckle.Buckled)
                    _buckle.TryUnbuckle(mob, null, buckle, popup: false);

                _transform.SetCoordinates(
                    mob,
                    new EntityCoordinates(fromMap, Vector2.Transform(xform.LocalPosition, args.FTLFrom)));

                _transform.SetWorldRotation(mob, args.FromRotation + rotation);
                FinalizePassenger(mob, arrived: false, forced: false);
            }
            catch (Exception e)
            {
                Log.Error($"arrivals: failed to leave {ToPrettyString(mob)} behind during FTL: {e}");
            }
        }
    }

    private void FindDumpChildren(EntityUid uid, List<EntityUid> toDump)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (HasComp<MobStateComponent>(uid) ||
            HasComp<ActorComponent>(uid) ||
            HasComp<ArrivalsPassengerComponent>(uid))
        {
            toDump.Add(uid);
            return;
        }

        var xform = Transform(uid);
        var children = xform.ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            FindDumpChildren(child, toDump);
        }
    }

    private void OnShuttleFtlCompleted(
        EntityUid uid,
        ArrivalsShuttleComponent comp,
        ref FTLCompletedEvent args)
    {
        HandleFtlCompleted(uid, comp);
    }

    internal void HandleFtlCompleted(EntityUid uid, ArrivalsShuttleComponent comp)
    {
        if (TerminatingOrDeleted(uid))
            return;

        switch (comp.State)
        {
            case ArrivalsShuttleState.InFlight:
                if (IsDockedToStation(uid, comp.Station))
                {
                    SetDocked(uid, comp, _timing.CurTime);
                }
                else
                {
                    // Do not start another FTL from inside the FTL completion callback. The next
                    // Update tick retries once the FTL cooldown component is gone.
                    comp.NextDockAttempt = _timing.CurTime;
                }
                break;
            case ArrivalsShuttleState.Departing:
                CleanupShuttle(uid, comp);
                break;
        }
    }

    private void OnDock(DockEvent ev)
    {
        TrySetDockedFromEvent(ev.GridAUid);
        TrySetDockedFromEvent(ev.GridBUid);
    }

    private void TrySetDockedFromEvent(EntityUid grid)
    {
        if (!TryComp<ArrivalsShuttleComponent>(grid, out var comp) ||
            comp.State != ArrivalsShuttleState.InFlight)
        {
            return;
        }

        if (IsDockedToStation(grid, comp.Station))
            SetDocked(grid, comp, _timing.CurTime);
    }

    #endregion

    #region Cleanup and evacuation

    internal void CleanupShuttle(EntityUid uid, ArrivalsShuttleComponent comp, bool force = false)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (!force && !TryDetachEveryone(uid))
        {
            Log.Error($"arrivals: could not evacuate players from {ToPrettyString(uid)}; delaying deletion.");
            comp.NextDepartureAttempt = _timing.CurTime + DockRetry;
            return;
        }

        ClearActiveShuttle(uid, comp.Station);
        comp.Announcer = null;
        QueueDel(uid);
    }

    private void OnShuttleShutdown(
        EntityUid uid,
        ArrivalsShuttleComponent comp,
        ComponentShutdown args)
    {
        ClearActiveShuttle(uid, comp.Station);

        if (!_roundEnding && !TerminatingOrDeleted(comp.Station))
        {
            try
            {
                TryDetachEveryone(uid);
            }
            catch (Exception e)
            {
                Log.Error($"arrivals: failed to evacuate shuttle {ToPrettyString(uid)} during shutdown: {e}");
            }
        }

        comp.Announcer = null;
    }

    private void ClearActiveShuttle(EntityUid shuttle, EntityUid station)
    {
        if (!TryComp<ArrivalsStationComponent>(station, out var stationComp))
            return;

        if (stationComp.ActiveShuttle == shuttle)
            stationComp.ActiveShuttle = null;
    }

    private bool TryDetachEveryone(EntityUid shuttle)
    {
        var toEvacuate = new HashSet<EntityUid>();

        var passengerQuery = EntityQueryEnumerator<ArrivalsPassengerComponent>();
        while (passengerQuery.MoveNext(out var mob, out var passenger))
        {
            if (passenger.Shuttle == shuttle)
                toEvacuate.Add(mob);
        }

        var actorQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out var mob, out _, out var xform))
        {
            if (xform.GridUid == shuttle)
                toEvacuate.Add(mob);
        }

        var mobQuery = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobQuery.MoveNext(out var mob, out _, out var xform))
        {
            if (xform.GridUid == shuttle)
                toEvacuate.Add(mob);
        }

        if (toEvacuate.Count == 0)
            return true;

        var success = true;
        foreach (var mob in toEvacuate)
        {
            if (TerminatingOrDeleted(mob))
                continue;

            try
            {
                var world = _transform.GetMapCoordinates(mob);

                if (TryComp<BuckleComponent>(mob, out var buckle) && buckle.Buckled)
                    _buckle.TryUnbuckle(mob, null, buckle, popup: false);

                // Leave the character at the exact world position instead of carrying them with the
                // shuttle or teleporting them to the station. SetCoordinates against the map itself is
                // deliberate: SetMapCoordinates would snap them back onto the shuttle grid underneath.
                var mapUid = _mapSystem.GetMap(world.MapId);
                _transform.SetCoordinates(mob, new EntityCoordinates(mapUid, world.Position));
                FinalizePassenger(mob, arrived: false, forced: false);
            }
            catch (Exception e)
            {
                success = false;
                Log.Error($"arrivals: failed to detach {ToPrettyString(mob)} from {ToPrettyString(shuttle)}: {e}");
            }
        }

        return success;
    }

    private void FinalizePassengersThatLeft()
    {
        var exited = new List<(EntityUid Mob, EntityUid Shuttle)>();
        var query = EntityQueryEnumerator<ArrivalsPassengerComponent, TransformComponent>();

        while (query.MoveNext(out var mob, out var passenger, out var xform))
        {
            if (TerminatingOrDeleted(mob) || xform.GridUid != passenger.Shuttle)
                exited.Add((mob, passenger.Shuttle));
        }

        foreach (var (mob, shuttle) in exited)
        {
            if (TerminatingOrDeleted(mob))
                continue;

            var arrived = false;
            if (TryComp<ArrivalsShuttleComponent>(shuttle, out var comp) &&
                TryComp(mob, out TransformComponent? xform) &&
                xform.GridUid is { } grid)
            {
                arrived = _station.GetOwningStation(grid) == comp.Station;
            }

            FinalizePassenger(mob, arrived, forced: false);
        }
    }

    internal void FinalizePassenger(EntityUid mob, bool arrived, bool forced)
    {
        if (!TryComp<ArrivalsPassengerComponent>(mob, out var passenger))
            return;

        if (TryComp<ArrivalsShuttleComponent>(passenger.Shuttle, out var shuttleComp) &&
            shuttleComp.Announcer is { } announcer &&
            TryComp<ActorComponent>(mob, out var passengerActor) &&
            passengerActor.PlayerSession is { } passengerSession)
        {
            _pvsOverride.RemoveSessionOverride(announcer, passengerSession);
        }

        RemComp<ArrivalsPassengerComponent>(mob);
        RemComp<PendingClockInComponent>(mob);
        RemComp<AutoOrientComponent>(mob);

        if (passenger.GaveFtlImmunity)
            RemComp<FTLSmashImmuneComponent>(mob);

        if (passenger.GaveGodmode)
            RemComp<GodmodeComponent>(mob);

        if (!TryComp<ActorComponent>(mob, out var actor) ||
            actor.PlayerSession is not { } session)
        {
            return;
        }

        var message = forced
            ? Loc.GetString("vg-arrivals-chat-forced-evac")
            : arrived
                ? Loc.GetString("vg-arrivals-chat-arrived")
                : Loc.GetString("vg-arrivals-chat-left-shuttle");

        _chatManager.ChatMessageToOne(
            ChatChannel.Server,
            message,
            message,
            EntityUid.Invalid,
            false,
            session.Channel);

        _antag.TryMakeLateJoinAntag(session);
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        _roundEnding = false;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _pendingWelcomes.Clear();
        _clientReady.Clear();
        _roundEnding = true;

        var shuttles = new List<EntityUid>();
        var shuttleQuery = EntityQueryEnumerator<ArrivalsShuttleComponent>();
        while (shuttleQuery.MoveNext(out var uid, out _))
            shuttles.Add(uid);

        foreach (var shuttle in shuttles)
            QueueDel(shuttle);

        var stationQuery = EntityQueryEnumerator<ArrivalsStationComponent>();
        while (stationQuery.MoveNext(out _, out var stationComp))
            stationComp.ActiveShuttle = null;

        if (_stagingMap is { } staging && Exists(staging))
            _mapSystem.QueueDeleteMap(_stagingMapId);

        _stagingMap = null;
        _stagingMapId = default;
        _stagingOffset = 0f;
    }

    #endregion

    #region Helpers

    private bool EnsureStagingMap(out MapId mapId)
    {
        if (_stagingMap is { } staging && Exists(staging))
        {
            mapId = _stagingMapId;
            return true;
        }

        _stagingMap = _mapSystem.CreateMap(out _stagingMapId);
        _stagingOffset = 0f;

        // Make the staging area read as bluespace rather than as an arbitrary empty map.
        var parallax = EnsureComp<ParallaxComponent>(_stagingMap.Value);
        parallax.Parallax = "FastSpace";

        mapId = _stagingMapId;
        return true;
    }

    private TimeSpan DockRetry => TimeSpan.FromSeconds(_cfg.GetCVar(VGCCVars.ArrivalsDockRetryInterval));

    internal int CountPassengers(EntityUid shuttle)
    {
        var count = 0;
        var query = EntityQueryEnumerator<ArrivalsPassengerComponent, TransformComponent>();
        while (query.MoveNext(out var mob, out var passenger, out var xform))
        {
            if (passenger.Shuttle != shuttle ||
                TerminatingOrDeleted(mob) ||
                xform.GridUid != shuttle)
            {
                continue;
            }

            count++;
        }

        return count;
    }

    private void RefreshAnnouncers()
    {
        var query = EntityQueryEnumerator<ArrivalsShuttleComponent>();
        while (query.MoveNext(out var shuttle, out var comp))
        {
            if (TerminatingOrDeleted(shuttle))
                continue;

            if (comp.Announcer is { } announcer &&
                Exists(announcer) &&
                !TerminatingOrDeleted(announcer) &&
                HasComp<ArrivalsAnnouncerComponent>(announcer))
            {
                continue;
            }

            comp.Announcer = FindAnnouncer(shuttle);
        }
    }

    private EntityUid? FindAnnouncer(EntityUid shuttle)
    {
        var query = EntityQueryEnumerator<ArrivalsAnnouncerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == shuttle || xform.ParentUid == shuttle)
                return uid;
        }

        return null;
    }

    private void EnsureDockBolts(EntityUid shuttle)
    {
        var docks = _docking.GetDocks(shuttle);
        if (docks.Count == 0)
            return;

        var allClosedAndBolted = true;
        foreach (var dock in docks)
        {
            if (!TryComp<DoorComponent>(dock, out var door) ||
                door.State != DoorState.Closed ||
                !TryComp<DoorBoltComponent>(dock, out var bolt) ||
                !bolt.BoltsDown)
            {
                allClosedAndBolted = false;
                break;
            }
        }

        if (!allClosedAndBolted)
            _docking.SetDockBolts(shuttle, true);
    }

    private bool IsArrivalsDock(EntityUid dock)
    {
        return TryComp<PriorityDockComponent>(dock, out var priority) &&
               priority.Tag?.Equals("DockArrivals") == true;
    }

    private bool IsDockedToStation(EntityUid shuttle, EntityUid station)
    {
        foreach (var dock in _docking.GetDocks(shuttle))
        {
            if (!dock.Comp.Docked || dock.Comp.DockedWith is not { } other)
                continue;

            var otherGrid = Transform(other).GridUid;
            if (otherGrid is { } grid && _station.GetOwningStation(grid) == station)
                return true;
        }

        return false;
    }

    private void AnnounceWelcome(
        EntityUid shuttle,
        ArrivalsShuttleComponent comp,
        string name,
        string jobName)
    {
        var stationName = Name(comp.Station);

        if (comp.State == ArrivalsShuttleState.Docked)
        {
            Announce(shuttle, comp, "vg-arrivals-announce-welcome-docked",
                ("name", name), ("station", stationName));
            return;
        }

        var eta = (int)(_cfg.GetCVar(VGCCVars.ArrivalsStartupTime) +
                        _cfg.GetCVar(VGCCVars.ArrivalsTravelTime));

        Announce(shuttle, comp, "vg-arrivals-announce-welcome",
            ("name", name), ("job", jobName), ("station", stationName), ("eta", eta));
    }

    private void Announce(EntityUid shuttle, ArrivalsShuttleComponent comp, string locKey, params (string, object)[] args)
    {
        var message = Loc.GetString(locKey, args);
        AnnounceText(shuttle, comp, message);
    }

    private void AnnounceText(EntityUid shuttle, ArrivalsShuttleComponent comp, string message)
    {
        // Resolve the wall-mounted announcer from the shuttle instead of relying only on a cached UID.
        // This also handles shuttles created before the map entity had finished initializing.
        var announcer = FindAnnouncer(shuttle) ?? comp.Announcer;
        comp.Announcer = announcer;
        LastAnnouncementSource = announcer;

        if (announcer is { } speaker &&
            Exists(speaker) &&
            !TerminatingOrDeleted(speaker) &&
            HasComp<ArrivalsAnnouncerComponent>(speaker))
        {
            _audio.PlayPvs(AnnouncementSound, speaker);
            _chat.TrySendInGameICMessage(
                speaker,
                message,
                InGameICChatType.Speak,
                hideChat: false,
                checkRadioPrefix: false);
            return;
        }

        // No announcer (destroyed or missing from a custom map): still deliver the information as text.
        Log.Warning($"arrivals: no announcer available for {ToPrettyString(shuttle)}; using chat fallback.");
        var query = EntityQueryEnumerator<ArrivalsPassengerComponent, ActorComponent>();
        while (query.MoveNext(out _, out var passenger, out var actor))
        {
            if (passenger.Shuttle != shuttle)
                continue;

            _chatManager.ChatMessageToOne(
                ChatChannel.Server,
                message,
                message,
                EntityUid.Invalid,
                false,
                actor.PlayerSession.Channel);
        }
    }

    #endregion
}
