using System;
using System.Threading.Tasks;
using Content.Server.Players.RateLimiting;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.CharacterHeadshot;
using Content.Shared.Cloning.Events;
using Content.Shared.DetailExaminable;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Trigger.Systems;
using Robust.Server.Player;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Log;
using Robust.Shared.Player;

namespace Content.Server._VanGuard.CharacterHeadshot;

/// <summary>
/// Server authority for character headshots: validates and caches images, attaches
/// immutable snapshots to characters, and serves card data to observers.
/// </summary>
public sealed partial class CharacterHeadshotSystem : EntitySystem
{
    private const string RateLimitKey = "CharacterHeadshot";

    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private ILogManager _logManager = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private PlayerRateLimitManager _rateLimit = default!;
    [Dependency] private ITaskManager _taskManager = default!;

    private CharacterHeadshotFetcher _fetcher = default!;
    private ISawmill _sawmill = default!;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = _logManager.GetSawmill("vanguard.headshot");
        _fetcher = new CharacterHeadshotFetcher(_configuration, _logManager);

        _rateLimit.Register(
            RateLimitKey,
            new RateLimitRegistration(
                VGCCVars.CharacterHeadshotRateLimitPeriod,
                VGCCVars.CharacterHeadshotRateLimitCount,
                null));

        SubscribeLocalEvent<CharacterProfileAppliedEvent>(OnProfileApplied);
        SubscribeLocalEvent<CharacterHeadshotComponent, CloningEvent>(OnCloning);
        SubscribeLocalEvent<CharacterHeadshotComponent, DnaScrambledEvent>(OnDnaScrambled);
        SubscribeNetworkEvent<HeadshotPreviewRequestEvent>(OnPreviewRequest);
        SubscribeNetworkEvent<CharacterHeadshotRequestEvent>(OnCardRequest);
    }

    public override void Shutdown()
    {
        _fetcher.Dispose();
        base.Shutdown();
    }

    private void OnProfileApplied(ref CharacterProfileAppliedEvent ev)
    {
        if (!_configuration.GetCVar(VGCCVars.CharacterHeadshotEnabled))
            return;

        if (!CharacterHeadshotUrl.TryNormalize(ev.Profile.HeadshotUrl, out var url))
            return;

        _ = AttachHeadshotAsync(ev.Entity, url);
    }

    private async Task AttachHeadshotAsync(EntityUid entity, string url)
    {
        try
        {
            var result = await _fetcher.FetchAsync(url, forceRefresh: false);
            if (!result.Success)
                return;

            _taskManager.RunOnMainThread(() =>
            {
                if (!Exists(entity) || !_configuration.GetCVar(VGCCVars.CharacterHeadshotEnabled))
                    return;

                AttachHeadshot(entity, result);
            });
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Headshot attach task failed: {e}");
        }
    }

    private void AttachHeadshot(EntityUid entity, CharacterHeadshotImageResult result)
    {
        if (!result.Success)
            return;

        var snapshot = EnsureComp<CharacterHeadshotSnapshotComponent>(entity);
        snapshot.Image = result.Image!;
        snapshot.Hash = result.Hash;

        // Add the network marker last so clients never see a marker without server data.
        EnsureComp<CharacterHeadshotComponent>(entity);
        _sawmill.Debug($"Attached headshot to {ToPrettyString(entity)} ({result.Hash}).");
    }

    private void OnCloning(Entity<CharacterHeadshotComponent> ent, ref CloningEvent args)
    {
        if (!TryComp<CharacterHeadshotSnapshotComponent>(ent, out var snapshot))
            return;

        var cloneSnapshot = EnsureComp<CharacterHeadshotSnapshotComponent>(args.CloneUid);
        cloneSnapshot.Image = snapshot.Image;
        cloneSnapshot.Hash = snapshot.Hash;
        EnsureComp<CharacterHeadshotComponent>(args.CloneUid);
    }

    private void OnDnaScrambled(Entity<CharacterHeadshotComponent> ent, ref DnaScrambledEvent args)
    {
        RemComp<CharacterHeadshotComponent>(ent);
        RemComp<CharacterHeadshotSnapshotComponent>(ent);
    }

    private async void OnPreviewRequest(HeadshotPreviewRequestEvent ev, EntitySessionEventArgs args)
    {
        try
        {
            if (!_configuration.GetCVar(VGCCVars.CharacterHeadshotEnabled))
            {
                SendPreviewResponse(ev.RequestId, null, CharacterHeadshotError.Disabled, args.SenderSession);
                return;
            }

            if (_rateLimit.CountAction(args.SenderSession, RateLimitKey) != RateLimitStatus.Allowed)
            {
                SendPreviewResponse(ev.RequestId, null, CharacterHeadshotError.RateLimited, args.SenderSession);
                return;
            }

            var result = await _fetcher.FetchAsync(ev.Url, forceRefresh: true);
            SendPreviewResponse(ev.RequestId, result.Image, result.Error, args.SenderSession);
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Headshot preview request failed: {e}");
            SendPreviewResponse(ev.RequestId, null, CharacterHeadshotError.FetchFailed, args.SenderSession);
        }
    }

    private void SendPreviewResponse(
        uint requestId,
        byte[]? image,
        CharacterHeadshotError error,
        ICommonSession session)
    {
        if (session.Status is not (SessionStatus.Connected or SessionStatus.InGame))
            return;

        RaiseNetworkEvent(
            new HeadshotPreviewResponseEvent(requestId, image, error),
            session.Channel);
    }

    private void OnCardRequest(CharacterHeadshotRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;

        if (session.Status is not (SessionStatus.Connected or SessionStatus.InGame))
            return;

        if (!_configuration.GetCVar(VGCCVars.CharacterHeadshotEnabled))
            return;

        if (_rateLimit.CountAction(session, RateLimitKey) != RateLimitStatus.Allowed)
            return;

        if (session.AttachedEntity is not { Valid: true } player)
            return;

        if (!TryGetEntity(ev.Target, out var target))
            return;

        if (!TryComp<CharacterHeadshotComponent>(target.Value, out _))
            return;

        if (!TryComp<CharacterHeadshotSnapshotComponent>(target.Value, out var snapshot))
            return;

        if (snapshot.Image.Length == 0)
            return;

        if (!_examine.CanExamine(player, target.Value) ||
            !_examine.IsInDetailsRange(player, target.Value))
        {
            return;
        }

        if (Identity.Name(target.Value, EntityManager) != MetaData(target.Value).EntityName)
            return;

        var description = TryComp<DetailExaminableComponent>(target.Value, out var detail)
            ? detail.Content
            : string.Empty;

        RaiseNetworkEvent(
            new CharacterHeadshotResponseEvent(
                ev.Target,
                ev.RequestId,
                true,
                MetaData(target.Value).EntityName,
                description,
                snapshot.Image),
            session.Channel);
        _sawmill.Debug($"Served headshot card for {ToPrettyString(target.Value)}.");
    }
}
