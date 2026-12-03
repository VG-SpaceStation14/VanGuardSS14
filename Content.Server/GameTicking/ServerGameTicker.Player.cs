using Content.Server._Corvax.Events;
using Content.Server._VanGuard.Administration; // VG-Tweak
using Content.Shared._VanGuard.CCVars; // VG-Tweak
using System.Globalization; // VG-Tweak
using Content.Corvax.Interfaces.Server;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.GameWindow;
using Content.Shared.Players;
using Content.Shared.Preferences;
using JetBrains.Annotations;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using System.Linq;

namespace Content.Server.GameTicking
{
    [UsedImplicitly]
    public sealed partial class ServerGameTicker
    {
        [Dependency] private IPlayerManager _playerManager = default!;

        private void InitializePlayer()
        {
            _playerManager.PlayerStatusChanged += PlayerStatusChanged;
            SubscribeLocalEvent<GhostJoinLobbyRequestEvent>(OnGhostJoinLobbyRequest); // CorvaxGoob-GoLobby
        }

        private async void PlayerStatusChanged(object? sender, SessionStatusEventArgs args)
        {
            var session = args.Session;

            if (Mind.TryGetMind(session.UserId, out var mindId, out var mind))
            {
                if (args.NewStatus != SessionStatus.Disconnected)
                {
                    _pvsOverride.AddSessionOverride(mindId.Value, session);
                }
            }

            DebugTools.Assert(session.GetMind() == mindId);

            switch (args.NewStatus)
            {
                case SessionStatus.Connected:
                {
                    AddPlayerToDb(args.Session.UserId.UserId);

                    // Always make sure the client has player data.
                    if (session.Data.ContentDataUncast == null)
                    {
                        var data = new ContentPlayerData(session.UserId, args.Session.Name);
                        data.Mind = mindId;
                        session.Data.ContentDataUncast = data;
                    }

                    // Make the player actually join the game.
                    // timer time must be > tick length
                    // Corvax-Queue-Start
                    if (!IoCManager.Instance!.TryResolveType<IServerJoinQueueManager>(out _))
                        Timer.Spawn(0, () => _playerManager.JoinGame(args.Session));
                    // Corvax-Queue-End

                    // VG-Tweak Start
                    PlayerRecord? record = null;
                    try
                    {
                        record = await _db.GetPlayerRecordByUserId(args.Session.UserId);
                    }
                    catch (Exception e)
                    {
                        Log.Error($"Failed to load player record for {args.Session.Name} ({args.Session.UserId}): {e}");
                    }

                    if (args.Session.Status == SessionStatus.Disconnected
                        || !_playerManager.TryGetSessionById(args.Session.UserId, out var currentSession)
                        || currentSession != args.Session)
                        break;

                    var firstConnection = record == null || Math.Abs((record.FirstSeenTime - record.LastSeenTime).TotalMinutes) < 600;

                    if (firstConnection)
                    {
                        // VG-Tweak Start
                        // Play the alert sound through a timer instead of inline:
                        // this handler runs inside the player connection
                        // handshake, and audio playback spawns a server-side
                        // audio entity and touches PVS, which must not happen on
                        // that stack. The timer keeps it on the game loop and is
                        // bounded to the next tick, unlike the unbounded auth API
                        // call below: deferring the sound behind that call spawns
                        // entities long after the join (e.g. after test pair
                        // cleanup, which reports them as leaked entities).
                        // The sound is also gated on a cvar: it spawns an audio
                        // entity on every connection, which breaks tests and is
                        // pointless on headless servers without admins.
                        if (Cfg.GetCVar(VGCCVars.NewPlayerJoinSound))
                        {
                            Timer.Spawn(0, () =>
                            {
                                if (args.Session.Status == SessionStatus.Disconnected
                                    || !_playerManager.TryGetSessionById(args.Session.UserId, out var sessionNow)
                                    || sessionNow != args.Session)
                                {
                                    return;
                                }

                                var clients = _adminManager.ActiveAdmins
                                    .Where(admin => _adminManager.GetAdminData(admin)?.Flags.HasFlag(AdminFlags.Adminchat) == true)
                                    .Select(p => p.Channel).ToList();

                                if (clients.Count == 0)
                                    return;

                                var filter = Filter.Empty();
                                foreach (var client in clients)
                                {
                                    var sessionAdmin = _playerManager.GetSessionByChannel(client);
                                    filter.AddPlayer(sessionAdmin);
                                }

                                // VG-Tweak: use the shared GameTicker audio system (upstream moved it there).
                                var soundPath = new SoundPathSpecifier("/Audio/Misc/bluealert.ogg");
                                var audioParams = AudioParams.Default.WithVolume(-8f);
                                Audio.PlayGlobal(soundPath, filter, false, audioParams);
                            });
                        }

                        var accountCreatedDate = await AuthApiHelper.GetAccountCreationDateAsync(
                            args.Session.UserId.ToString());

                        if (args.Session.Status == SessionStatus.Disconnected
                            || !_playerManager.TryGetSessionById(args.Session.UserId, out var sessionAfterApi)
                            || sessionAfterApi != args.Session)
                        {
                            break;
                        }

                        var accountCreated = accountCreatedDate?.ToString(
                            "dd.MM.yyyy",
                            CultureInfo.InvariantCulture) ?? "неизвестно";


                        _chatManager.SendAdminAnnouncement(
                            Loc.GetString("player-new-join-message",
                                ("name", args.Session.Name),
                                ("hasSeen", record != null),
                                ("firstSeen", record?.FirstSeenTime.DateTime ?? DateTime.MinValue),
                                ("accountCreated", accountCreated)),
                            flagBlacklist: null,
                            flagWhitelist: null
                        );
                        // VG-Tweak End
                    }
                    else
                    {
                        _chatManager.SendAdminAnnouncement(Loc.GetString("player-join-message", ("name", args.Session.Name)), null, null);
                    }
                    // VG-Tweak End

                    RaiseNetworkEvent(GetConnectionStatusMsg(), session.Channel);

                    if (firstConnection && Cfg.GetCVar(CCVars.AdminNewPlayerJoinSound))
                        Audio.PlayGlobal(new SoundPathSpecifier("/Audio/Effects/newplayerping.ogg"),
                            Filter.Empty().AddPlayers(_adminManager.ActiveAdmins), false,
                            audioParams: new AudioParams { Volume = -5f });

                    if (LobbyEnabled && _roundStartCountdownHasNotStartedYetDueToNoPlayers)
                    {
                        _roundStartCountdownHasNotStartedYetDueToNoPlayers = false;
                        _roundStartTime = Timing.CurTime + LobbyDuration;
                    }

                    break;
                }

                case SessionStatus.InGame:
                {
                    _userDb.ClientConnected(session);

                    if (mind == null)
                    {
                        if (LobbyEnabled)
                            PlayerJoinLobby(session);
                        else
                            SpawnWaitDb();

                        Admin.Add(LogType.Connection, LogImpact.Low, $"User {args.Session:Player} attached to {(args.Session.AttachedEntity != null ? ToPrettyString(args.Session.AttachedEntity) : "nothing"):entity} connected to the game.");
                        break;
                    }

                    if (mind.CurrentEntity == null || Deleted(mind.CurrentEntity))
                    {
                        DebugTools.Assert(mind.CurrentEntity == null, "a mind's current entity was deleted without updating the mind");

                        // This player is joining the game with an existing mind, but the mind has no entity.
                        // Their entity was probably deleted sometime while they were disconnected, or they were an observer.
                        // Instead of allowing them to spawn in, we will dump and their existing mind in an observer ghost.
                        SpawnObserverWaitDb();
                    }
                    else
                    {
                        if (_playerManager.SetAttachedEntity(session, mind.CurrentEntity))
                        {
                            PlayerJoinGame(session);
                        }
                        else
                        {
                            Log.Error(
                                $"Failed to attach player {session} with mind {ToPrettyString(mindId)} to its current entity {ToPrettyString(mind.CurrentEntity)}");
                            SpawnObserverWaitDb();
                        }
                    }

                    Admin.Add(LogType.Connection, LogImpact.Low, $"User {args.Session:Player} attached to {(args.Session.AttachedEntity != null ? ToPrettyString(args.Session.AttachedEntity) : "nothing"):entity} connected to the game.");

                    break;
                }

                case SessionStatus.Disconnected:
                {
                    _chatManager.SendAdminAnnouncement(Loc.GetString("player-leave-message", ("name", args.Session.Name)));
                    if (mindId != null)
                    {
                        _pvsOverride.RemoveSessionOverride(mindId.Value, session);
                    }

                    // Corvax-Queue-start: Delete data only if player was in game
                    if (_playerGameStatuses.ContainsKey(args.Session.UserId))
                    {
                    _userDb.ClientDisconnected(session);

                    Admin.Add(LogType.Connection, LogImpact.Low, $"User {args.Session:Player} attached to {(args.Session.AttachedEntity != null ? ToPrettyString(args.Session.AttachedEntity) : "nothing"):entity} disconnected from the game.");
                    }
                    // Corvax-Queue-end
                    break;
                }
            }
            //When the status of a player changes, update the server info text
            UpdateInfoText();

            async void SpawnWaitDb()
            {
                try
                {
                    await _userDb.WaitLoadComplete(session);
                }
                catch (OperationCanceledException)
                {
                    // Bail, user must've disconnected or something.
                    Log.Debug($"Database load cancelled while waiting to spawn {session}");
                    return;
                }

                SpawnPlayer(session, EntityUid.Invalid);
            }

            async void SpawnObserverWaitDb()
            {
                try
                {
                    await _userDb.WaitLoadComplete(session);
                }
                catch (OperationCanceledException)
                {
                    // Bail, user must've disconnected or something.
                    Log.Debug($"Database load cancelled while waiting to spawn {session}");
                    return;
                }

                JoinAsObserver(session);
            }

            async void AddPlayerToDb(Guid id)
            {
                if (RoundId != 0 && RunLevel != GameRunLevel.PreRoundLobby)
                {
                    await _db.AddRoundPlayers(RoundId, id);
                }
            }
        }

        public HumanoidCharacterProfile GetPlayerProfile(ICommonSession p)
        {
            return (HumanoidCharacterProfile) _prefsManager.GetPreferences(p.UserId).SelectedCharacter;
        }

        public override void PlayerJoinGame(ICommonSession session, bool silent = false)
        {
            if (!silent)
                _chatManager.DispatchServerMessage(session, Loc.GetString("game-ticker-player-join-game-message"));

            _playerGameStatuses[session.UserId] = PlayerGameStatus.JoinedGame;
            _db.AddRoundPlayers(RoundId, session.UserId);

            if (_adminManager.HasAdminFlag(session, AdminFlags.Admin))
            {
                if (AllRoundGameRules.Count > 0)
                {
                    // TODO: Try version of this method
                    var rulesMessage = GetGameRulesListMessage(true);
                    _chatManager.SendAdminAnnouncementMessage(session, Loc.GetString("starting-rule-selected-preset", ("preset", rulesMessage)));
                }
            }

            // TODO: We may not need to network this anymore >:D
            RaiseNetworkEvent(new TickerJoinGameEvent(), session.Channel);
        }

        private void PlayerJoinLobby(ICommonSession session)
        {
            _playerGameStatuses[session.UserId] = LobbyEnabled ? PlayerGameStatus.NotReadyToPlay : PlayerGameStatus.ReadyToPlay;
            _db.AddRoundPlayers(RoundId, session.UserId);

            var client = session.Channel;
            RaiseNetworkEvent(new TickerJoinLobbyEvent(), client);
            RaiseNetworkEvent(GetStatusMsg(session), client);
            RaiseNetworkEvent(GetInfoMsg(), client);
            RaiseLocalEvent(new PlayerJoinedLobbyEvent(session));
        }

        // Corvax-Changes-Start
        private void OnGhostJoinLobbyRequest(GhostJoinLobbyRequestEvent ev)
        {
            PlayerJoinLobby(ev.Session);
        }
        // Corvax-Changes-End

        private void ReqWindowAttentionAll()
        {
            RaiseNetworkEvent(new RequestWindowAttentionEvent());
        }
    }

    public sealed class PlayerJoinedLobbyEvent : EntityEventArgs
    {
        public readonly ICommonSession PlayerSession;

        public PlayerJoinedLobbyEvent(ICommonSession playerSession)
        {
            PlayerSession = playerSession;
        }
    }
}
