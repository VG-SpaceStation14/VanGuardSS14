using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Targeting;
using Content.Shared.CombatMode;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Medicine.Targeting;

/// <summary>
///     Validates and stores the body part a player is aiming at.
/// </summary>
public sealed partial class TargetingSystem : EntitySystem
{
    [Dependency] private Anatomy.AnatomySystem _anatomy = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<SelectTargetPartEvent>(OnSelectTarget);
        SubscribeLocalEvent<CombatModeComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<CombatModeComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<CombatModeComponent, ComponentStartup>(OnCombatModeStartup);
        _anatomy.PartSevered += OnPartSevered;
    }

    /// <summary>
    ///     The targeting widget is only meaningful for a mind-controlled combat-capable mob.
    ///     A body without a mind (or an observer) has nothing to aim; giving every anatomy body
    ///     the component also made the HUD target/damage doll appear for ghosts.
    /// </summary>
    private void OnMindAdded(Entity<CombatModeComponent> ent, ref MindAddedMessage args)
    {
        if (HasComp<GhostComponent>(ent.Owner))
            return;

        EnsureComp<TargetingComponent>(ent.Owner);
    }

    private void OnMindRemoved(Entity<CombatModeComponent> ent, ref MindRemovedMessage args)
    {
        if (HasComp<TargetingComponent>(ent.Owner))
            RemComp<TargetingComponent>(ent.Owner);
    }

    private void OnCombatModeStartup(Entity<CombatModeComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<MindContainerComponent>(ent.Owner, out var mind)
            || !mind.HasMind
            || HasComp<GhostComponent>(ent.Owner))
        {
            return;
        }

        EnsureComp<TargetingComponent>(ent.Owner);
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
        {
            if (!_prototype.TryIndex(msg.Part, out AnatomyPartPrototype? partProto) || !partProto.SelectableWhenAbsent)
                return;
        }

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
