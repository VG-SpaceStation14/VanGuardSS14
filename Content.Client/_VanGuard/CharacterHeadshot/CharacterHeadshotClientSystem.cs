using System;
using Content.Client.Examine;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.CharacterHeadshot;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._VanGuard.CharacterHeadshot;

/// <summary>
/// Client-side headshot preview and Details tooltip plumbing.
/// </summary>
public sealed partial class CharacterHeadshotClientSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private ExamineSystem _examine = default!;
    [Dependency] private IClyde _clyde = default!;

    private uint _nextDetailsRequest;
    private uint _pendingDetailsRequest;
    private NetEntity _pendingDetailsTargetId;
    private EntityUid _pendingDetailsTarget;

    public event Action<HeadshotPreviewResponseEvent>? PreviewReceived;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CharacterHeadshotDetailsOpenedEvent>(OnDetailsOpened);
        SubscribeNetworkEvent<HeadshotPreviewResponseEvent>(OnPreviewResponse);
        SubscribeNetworkEvent<CharacterHeadshotResponseEvent>(OnDetailsResponse);
    }

    private void OnDetailsOpened(ref CharacterHeadshotDetailsOpenedEvent ev)
    {
        if (!_configuration.GetCVar(VGCCVars.CharacterHeadshotEnabled))
            return;

        if (!HasComp<CharacterHeadshotComponent>(ev.Target))
            return;

        var requestId = ++_nextDetailsRequest;
        _pendingDetailsRequest = requestId;
        _pendingDetailsTargetId = GetNetEntity(ev.Target);
        _pendingDetailsTarget = ev.Target;

        RaiseNetworkEvent(new CharacterHeadshotRequestEvent(_pendingDetailsTargetId, requestId));
    }

    public void RequestPreview(uint requestId, string url)
    {
        RaiseNetworkEvent(new HeadshotPreviewRequestEvent(requestId, url));
    }

    private void OnPreviewResponse(HeadshotPreviewResponseEvent ev)
    {
        PreviewReceived?.Invoke(ev);
    }

    private void OnDetailsResponse(CharacterHeadshotResponseEvent ev)
    {
        if (!ev.Success ||
            ev.RequestId != _pendingDetailsRequest ||
            ev.Target != _pendingDetailsTargetId)
        {
            return;
        }

        var target = _pendingDetailsTarget;
        _pendingDetailsRequest = 0;
        _pendingDetailsTargetId = default;

        var texture = CharacterHeadshotTexture.TryLoad(ev.Image, _clyde);
        _examine.SetCharacterHeadshot(target, texture);
    }
}
