using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Medicine.Targeting;

/// <summary>
///     Validates and stores the body part a player is aiming at.
/// </summary>
public sealed partial class TargetingSystem : EntitySystem
{
    [Dependency] private Anatomy.AnatomySystem _anatomy = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<SelectTargetPartEvent>(OnSelectTarget);
        _anatomy.PartSevered += OnPartSevered;
    }

    private void OnSelectTarget(SelectTargetPartEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } body)
            return;

        if (!_anatomy.EnsureAnatomy(body, out _))
            return;

        if (!TryComp<TargetingComponent>(body, out var targeting))
            return;

        if (!_anatomy.TryGetPart(body, msg.Part, out _))
            return;

        if (targeting.Selected is { } current && current.Id == msg.Part)
            return;

        targeting.Selected = msg.Part;
        targeting.Body = GetNetEntity(body);
        Dirty(body, targeting);
    }

    private void OnPartSevered(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (!TryComp<TargetingComponent>(body, out var targeting))
            return;

        if (targeting.Selected is not { } selected || selected != part)
            return;

        targeting.Selected = null;
        Dirty(body, targeting);
    }
}
