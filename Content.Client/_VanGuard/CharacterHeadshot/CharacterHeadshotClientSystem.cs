using System;
using Content.Shared._VanGuard.CCVars;
using Content.Shared._VanGuard.CharacterHeadshot;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._VanGuard.CharacterHeadshot;

/// <summary>
/// Client-side headshot examination and preview plumbing.
/// </summary>
public sealed partial class CharacterHeadshotClientSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    private CharacterHeadshotWindow? _window;
    private uint _nextCardRequest;
    private uint _pendingCardRequest;
    private NetEntity _pendingCardTarget;

    public event Action<HeadshotPreviewResponseEvent>? PreviewReceived;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CharacterHeadshotComponent, GetVerbsEvent<ExamineVerb>>(OnGetExamineVerbs);
        SubscribeNetworkEvent<HeadshotPreviewResponseEvent>(OnPreviewResponse);
        SubscribeNetworkEvent<CharacterHeadshotResponseEvent>(OnCardResponse);
    }

    private void OnGetExamineVerbs(Entity<CharacterHeadshotComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        if (!_configuration.GetCVar(VGCCVars.CharacterHeadshotEnabled))
            return;

        if (Identity.Name(args.Target, EntityManager) != MetaData(args.Target).EntityName)
            return;

        var inRange = _examine.IsInDetailsRange(args.User, ent);

        var verb = new ExamineVerb
        {
            Act = () => RequestCard(ent.Owner),
            Text = Loc.GetString("character-headshot-examine-verb"),
            Category = VerbCategory.Examine,
            Disabled = !inRange,
            Message = inRange ? null : Loc.GetString("character-headshot-examine-verb-disabled"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/examine.svg.192dpi.png")),
            ClientExclusive = true,
            ShowOnExamineTooltip = false,
        };

        args.Verbs.Add(verb);
    }

    public void RequestPreview(uint requestId, string url)
    {
        RaiseNetworkEvent(new HeadshotPreviewRequestEvent(requestId, url));
    }

    public void RequestCard(EntityUid target)
    {
        var requestId = ++_nextCardRequest;
        _pendingCardRequest = requestId;
        _pendingCardTarget = GetNetEntity(target);

        RaiseNetworkEvent(new CharacterHeadshotRequestEvent(_pendingCardTarget, requestId));
    }

    private void OnPreviewResponse(HeadshotPreviewResponseEvent ev)
    {
        PreviewReceived?.Invoke(ev);
    }

    private void OnCardResponse(CharacterHeadshotResponseEvent ev)
    {
        if (!ev.Success ||
            ev.RequestId != _pendingCardRequest ||
            ev.Target != _pendingCardTarget)
        {
            return;
        }

        _window?.Close();
        _window = null;

        var window = new CharacterHeadshotWindow();
        window.OnClose += () =>
        {
            if (_window == window)
                _window = null;
        };

        window.SetCharacter(ev.Name, ev.Description, ev.Image);
        _window = window;
        window.OpenCentered();
    }
}
