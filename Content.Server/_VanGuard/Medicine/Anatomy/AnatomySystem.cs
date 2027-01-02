using System.Linq;
using System.Numerics;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Surgery;
using Content.Shared.Body;
using Content.Shared.Movement.Components;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Server._VanGuard.Medicine.Blood;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Why <see cref="AnatomySystem.TryAttachPart"/> refused to reattach a limb.
/// </summary>
public enum AttachPartFailure : byte
{
    None,
    NotSevered,
    AlreadyAttached,
    AlreadyPresent,
    Unsupported,
    WrongCategory,
    ParentMissing,
    NoBody,
    InsertFailed,
}

/// <summary>
///     Builds and maintains the anatomical model of a body.
/// </summary>
/// <remarks>
///     The model is derived from the organs that actually exist in the body, so it can never
///     disagree with <see cref="BodyComponent"/> about which parts are present. Species-specific
///     parts are grown on demand from a <see cref="AnatomyProfilePrototype"/>.
/// </remarks>
public sealed partial class AnatomySystem : EntitySystem
{
    public const string SeveredChildrenContainer = "VGSeveredChildren";
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private OrganRelationSystem _relations = default!;
    [Dependency] private IGameTiming _timing = default!;
    private readonly Dictionary<EntityUid, Vector2> _lastDirections = new();
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private BloodTypeSystem _bloodType = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<ProtoId<OrganCategoryPrototype>, ProtoId<AnatomyPartPrototype>> _partByCategory = new();
    private readonly Dictionary<string, ProtoId<AnatomyProfilePrototype>> _profilesBySpecies = new();
    private ProtoId<AnatomyProfilePrototype>? _fallbackProfile;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HumanoidProfileComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MedicalAnatomyComponent, ComponentInit>(OnAnatomyInit);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<MedicalAnatomyComponent, ComponentStartup>(OnAnatomyStartup);
        SubscribeLocalEvent<MedicalAnatomyComponent, PartSeveredEvent>(OnPartSevered);
        SubscribeLocalEvent<MedicalAnatomyComponent, PartAttachedEvent>(OnPartAttached);
        SubscribeLocalEvent<BodyComponent, OrganInsertedIntoEvent>(OnOrganInserted);
        SubscribeLocalEvent<BodyComponent, OrganRemovedFromEvent>(OnOrganRemoved);

        CachePrototypes();
    }

    private void CachePrototypes()
    {
        _partByCategory.Clear();
        _profilesBySpecies.Clear();
        _fallbackProfile = null;

        foreach (var part in _proto.EnumeratePrototypes<AnatomyPartPrototype>())
            _partByCategory.TryAdd(part.Category, part.ID);

        foreach (var profile in _proto.EnumeratePrototypes<AnatomyProfilePrototype>())
        {
            if (profile.Species.Count == 0 && _fallbackProfile == null)
                _fallbackProfile = profile.ID;

            foreach (var species in profile.Species)
                _profilesBySpecies.TryAdd(species.Id, profile.ID);
        }
    }

    private void OnMapInit(Entity<HumanoidProfileComponent> ent, ref MapInitEvent args)
    {
        EnsureAnatomy(ent.Owner);
    }

    private void OnAnatomyStartup(Entity<MedicalAnatomyComponent> ent, ref ComponentStartup args)
    {
        EnsureAnatomy(ent.Owner);
    }

    /// <summary>
    ///     Raised when a part is severed. The engine allows only one subscription per component and
    ///     event pair, so this system is the single subscriber and re-exposes the event to other
    ///     systems through plain C# events.
    /// </summary>
    public event Action<EntityUid, ProtoId<AnatomyPartPrototype>>? PartSevered;

    public event Action<EntityUid, ProtoId<AnatomyPartPrototype>>? PartAttached;

    private void OnPartSevered(Entity<MedicalAnatomyComponent> ent, ref PartSeveredEvent args)
    {
        PartSevered?.Invoke(args.Body, args.Part);
    }

    private void OnPartAttached(Entity<MedicalAnatomyComponent> ent, ref PartAttachedEvent args)
    {
        PartAttached?.Invoke(args.Body, args.Part);
    }

    private void OnAnatomyInit(Entity<MedicalAnatomyComponent> ent, ref ComponentInit args)
    {
        EnsureAnatomy(ent.Owner);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        CachePrototypes();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _speciesCheckAccumulator += frameTime;
        if (_speciesCheckAccumulator < 1f)
            return;

        _speciesCheckAccumulator = 0f;
        var query = EntityQueryEnumerator<MedicalAnatomyComponent, HumanoidProfileComponent>();
        while (query.MoveNext(out var uid, out var anatomy, out var profile))
        {
            if (anatomy.Profile is null)
            {
                EnsureAnatomy(uid, out anatomy);
                continue;
            }

            if (anatomy.AppliedSpecies == profile.Species.Id)
            {
                // A body can be built before its organ container is ready to accept the
                // species augments (wings/tails). Keep retrying instead of leaving the
                // selector permanently without those parts.
                TryGrowMissingAugments(uid, anatomy);
                continue;
            }

            Build(uid, anatomy);
        }
    }

    private float _speciesCheckAccumulator;

    private void OnOrganInserted(Entity<BodyComponent> ent, ref OrganInsertedIntoEvent args)
    {
        if (!TryComp<MedicalAnatomyComponent>(ent, out var anatomy))
            return;

        RefreshPart(ent, args.Organ, anatomy);
    }

    private void OnOrganRemoved(Entity<BodyComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (!TryComp<MedicalAnatomyComponent>(ent, out var anatomy))
            return;

        if (TryComp<MedicalPartComponent>(args.Organ, out var part))
        {
            anatomy.Parts.Remove(part.Part);
            part.Integrity = 0f;
            Dirty(args.Organ, part);
        }
    }

    /// <summary>
    ///     Ensures an entity has a valid anatomy. Safe to call from any medical entry point; the
    ///     call is cheap when the model is already built.
    /// </summary>
    public bool EnsureAnatomy(EntityUid body)
    {
        return EnsureAnatomy(body, out _);
    }

    public bool EnsureAnatomy(EntityUid body, out MedicalAnatomyComponent anatomy)
    {
        if (TryComp<MedicalAnatomyComponent>(body, out anatomy!))
        {
            if (anatomy.Profile is not null)
            {
                if (!SpeciesChanged(body, anatomy))
                {
                    // The organ container may not have been ready when the model was first built, so
                    // missing augments are retried here. GrowAugments skips organs that already exist.
                    TryGrowMissingAugments(body, anatomy);
                    return true;
                }
            }
        }
        else
        {
            if (!HasComp<HumanoidProfileComponent>(body) || !HasComp<BodyComponent>(body))
                return false;

            anatomy = EnsureComp<MedicalAnatomyComponent>(body);

            // ComponentStartup may have already built the model synchronously.
            if (anatomy.Profile is not null)
                return true;
        }

        if (anatomy.Initializing)
            return anatomy.Profile is not null;

        anatomy.Initializing = true;
        try
        {
            Build(body, anatomy);
        }
        finally
        {
            anatomy.Initializing = false;
        }

        return anatomy.Profile is not null;
    }

    /// <summary>
    ///     Adds the augments of the body's anatomy profile that are still missing. A body can be
    ///     built before its organ container accepts inserts, so the augments are retried until they
    ///     are all in place.
    /// </summary>
    private void TryGrowMissingAugments(EntityUid body, MedicalAnatomyComponent anatomy)
    {
        if (anatomy.Initializing)
            return;

        if (anatomy.Profile is not { } profileId)
            return;

        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return;

        var profile = _proto.Index(profileId);
        anatomy.Initializing = true;
        try
        {
            GrowAugments(body, bodyComp, profile, anatomy);
        }
        finally
        {
            anatomy.Initializing = false;
        }
    }

    private void Build(EntityUid body, MedicalAnatomyComponent anatomy)
    {
        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return;

        var profileId = ResolveProfile(body);
        if (profileId is not { } id)
            return;

        var profile = _proto.Index(id);

        anatomy.Profile = id;
        anatomy.AppliedSpecies = TryComp<HumanoidProfileComponent>(body, out var humanoidProfile)
            ? humanoidProfile.Species.Id
            : null;
        GrowAugments(body, bodyComp, profile, anatomy);

        anatomy.Parts.Clear();
        foreach (var part in _proto.EnumeratePrototypes<AnatomyPartPrototype>())
        {
            var organ = FindOrgan(bodyComp, part.Category);
            if (organ is not { } organUid)
                continue;

            var partComp = EnsureComp<MedicalPartComponent>(organUid);
            partComp.Part = part.ID;
            partComp.MaxIntegrity = part.MaxIntegrity;
            partComp.Integrity = Math.Max(0f, part.MaxIntegrity - partComp.Damage.GetTotal().Float());
            Dirty(organUid, partComp);
            anatomy.Parts[part.ID] = organUid;
        }

        SeedUnattributed(body, anatomy, profile);

        _bloodType.EnsureType(body);
        EnsureSurgeryUi(body);
        Dirty(body, anatomy);
    }

    /// <summary>
    ///     Moves damage that exists on the body but not on any part into
    ///     <see cref="MedicalAnatomyComponent.Unattributed"/> so the invariant holds from the start.
    /// </summary>
    private void SeedUnattributed(EntityUid body, MedicalAnatomyComponent anatomy, AnatomyProfilePrototype profile)
    {
        if (!TryComp<DamageableComponent>(body, out var damageable))
            return;

#pragma warning disable CS0618
        var bodyDamage = _damageable.GetAllDamage((body, damageable));
#pragma warning restore CS0618
        var localized = AnatomyData.FilterLocalized(bodyDamage, profile);
        var parts = new DamageSpecifier();
        foreach (var organ in anatomy.Parts.Values)
        {
            if (TryComp<MedicalPartComponent>(organ, out var part))
                parts += part.Damage;
        }

        anatomy.Unattributed = localized - parts;
        AnatomyData.ClampNonNegative(anatomy.Unattributed);
    }

    /// <summary>
    ///     Resolves the doll sprite state prefix for a part, taking species-specific art into account.
    /// </summary>
    public string? GetDollState(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (!_proto.TryIndex(part, out var partProto))
            return null;

        if (TryComp<HumanoidProfileComponent>(body, out var humanoid)
            && partProto.SpeciesDollStates.TryGetValue(humanoid.Species, out var speciesState))
            return speciesState;

        return partProto.DollState;
    }

    /// <summary>
    ///     Whether the body can anatomically have this part. Standard parts are always supported;
    ///     augment parts are supported only for species listed on the augment entry.
    /// </summary>
    public bool IsPartSupported(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (!EnsureAnatomy(body, out var anatomy) || anatomy.Profile is not { } profileId)
            return false;

        if (anatomy.Parts.ContainsKey(part))
            return true;

        if (!_proto.TryIndex(part, out var partProto))
            return false;

        var profile = _proto.Index(profileId);
        var hasAugment = false;
        var species = TryComp<HumanoidProfileComponent>(body, out var humanoid) ? humanoid.Species : default;

        foreach (var augment in profile.Augments)
        {
            if (augment.Category != partProto.Category)
                continue;

            hasAugment = true;

            if (augment.Species.Count == 0 || augment.Species.Contains(species))
                return true;
        }

        // A category that no augment provides belongs to the base body plan (head, arms, ...).
        return !hasAugment;
    }

    private bool SpeciesChanged(EntityUid body, MedicalAnatomyComponent anatomy)
    {
        if (!TryComp<HumanoidProfileComponent>(body, out var humanoid))
            return true;

        return anatomy.AppliedSpecies != humanoid.Species.Id;
    }

    private ProtoId<AnatomyProfilePrototype>? ResolveProfile(EntityUid body)
    {
        if (TryComp<HumanoidProfileComponent>(body, out var humanoid))
        {
            if (_profilesBySpecies.TryGetValue(humanoid.Species.Id, out var profile))
                return profile;
        }

        return _fallbackProfile;
    }

    private void GrowAugments(EntityUid body, BodyComponent bodyComp, AnatomyProfilePrototype profile, MedicalAnatomyComponent anatomy)
    {
        if (!TryComp<HumanoidProfileComponent>(body, out var humanoid))
            return;

        var xform = Transform(body);
        var coords = xform.Coordinates;

        foreach (var augment in profile.Augments)
        {
            if (FindOrgan(bodyComp, augment.Category) != null)
                continue;

            if (_partByCategory.TryGetValue(augment.Category, out var partId)
                && anatomy.SeveredVisuals.ContainsKey(partId))
            {
                continue;
            }

            if (augment.Species.Count > 0 && !augment.Species.Contains(humanoid.Species))
                continue;

            var organ = Spawn(augment.Organ, coords);

            // The organ container is not always ready when the anatomy is first built, for example
            // while the body is still being set up. Retry on the next build instead of dropping the
            // augment and leaving the body incomplete.
            if (!_container.Insert(organ, bodyComp.Organs!, containerXform: xform))
            {
                Del(organ);
                continue;
            }

            EntityUid? parent = null;
            if (augment.AttachTo is { } attachTo && TryGetPartByProto(body, attachTo, out var parentOrgan))
                parent = parentOrgan;
            else if (FindOrgan(bodyComp, new ProtoId<OrganCategoryPrototype>("Torso")) is { } torso)
                parent = torso;

            if (parent is { } parentUid && HasComp<ParentOrganComponent>(parentUid) && HasComp<ChildOrganComponent>(organ))
                _relations.Relate(parentUid, organ);
        }
    }

    private EntityUid? FindOrgan(BodyComponent body, ProtoId<OrganCategoryPrototype> category)
    {
        foreach (var organ in body.Organs?.ContainedEntities ?? [])
        {
            if (TryComp<OrganComponent>(organ, out var organComp) && organComp.Category == category)
                return organ;
        }

        return null;
    }

    private void RefreshPart(EntityUid body, EntityUid organ, MedicalAnatomyComponent anatomy)
    {
        if (!TryComp<OrganComponent>(organ, out var organComp) || organComp.Category is not { } category)
            return;

        if (!_partByCategory.TryGetValue(category, out var partId))
            return;

        var part = EnsureComp<MedicalPartComponent>(organ);
        part.Part = partId;
        var proto = _proto.Index(partId);
        part.MaxIntegrity = proto.MaxIntegrity;
        part.Integrity = Math.Max(0f, proto.MaxIntegrity - part.Damage.GetTotal().Float());
        Dirty(organ, part);
        anatomy.Parts[partId] = organ;
        Dirty(body, anatomy);
    }

    private void EnsureSurgeryUi(EntityUid body)
    {
        EnsureComp<UserInterfaceComponent>(body);
        _ui.SetUi(body, SurgeryUiKey.Key, new InterfaceData("SurgeryBoundUserInterface"));
    }

    /// <summary>
    ///     Returns the organ that currently represents the given part.
    /// </summary>
    public bool TryGetPart(EntityUid body, ProtoId<AnatomyPartPrototype> part, out EntityUid organ)
    {
        organ = EntityUid.Invalid;
        if (!EnsureAnatomy(body, out var anatomy))
            return false;

        if (!anatomy.Parts.TryGetValue(part, out organ))
            return false;

        return !TryComp<MedicalPartComponent>(organ, out var partComp) || !partComp.Severed;
    }

    public bool TryGetPartByProto(EntityUid body, ProtoId<AnatomyPartPrototype> part, out EntityUid organ)
    {
        return TryGetPart(body, part, out organ);
    }

    /// <summary>
    ///     Returns the organ that currently represents the given part, even if it is severed.
    /// </summary>
    public bool TryGetPartOrgan(EntityUid body, ProtoId<AnatomyPartPrototype> part, out EntityUid organ)
    {
        organ = EntityUid.Invalid;
        return EnsureAnatomy(body, out var anatomy) && anatomy.Parts.TryGetValue(part, out organ);
    }

    public IEnumerable<(ProtoId<AnatomyPartPrototype> Part, EntityUid Organ, MedicalPartComponent Comp)> EnumerateParts(EntityUid body)
    {
        if (!EnsureAnatomy(body, out var anatomy))
            yield break;

        foreach (var (part, organ) in anatomy.Parts.ToArray())
        {
            if (!TryComp<MedicalPartComponent>(organ, out var comp))
                continue;

            yield return (part, organ, comp);
        }
    }

    /// <summary>
    ///     Returns the anatomy profile currently applied to a body.
    /// </summary>
    public AnatomyProfilePrototype? GetProfile(EntityUid body)
    {
        if (!EnsureAnatomy(body, out var anatomy) || anatomy.Profile is not { } profileId)
            return null;

        return _proto.Index(profileId);
    }

    /// <summary>
    ///     Severes a part from the body, transferring its damage to the body's unattributed pool so
    ///     that total health does not change.
    /// </summary>
    public bool SeverPart(EntityUid body, EntityUid organ, MedicalAnatomyComponent anatomy, MedicalPartComponent part)
    {
        if (part.Severed)
            return false;

        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return false;

        // An arm and its hand are one item. Store the attached child part inside the parent
        // instead of dropping a second limb; AttachPart restores it automatically.
        foreach (var child in _relations.AllChildren(organ).Select(c => c.Owner).ToList())
        {
            if (!TryComp<MedicalPartComponent>(child, out var childPart) || childPart.Severed)
                continue;

            RememberSeveredVisual(anatomy, child, childPart);

            if (!_container.Remove(child, bodyComp.Organs, reparent: false))
                continue;

            part.Damage = part.Damage + childPart.Damage;
            childPart.Damage = new DamageSpecifier();
            part.BleedRate += childPart.BleedRate;
            childPart.BleedRate = 0f;
            childPart.BleedSuppressed = true;
            childPart.Severed = true;
            childPart.Integrity = 0f;
            childPart.SeveredColor = null;

            ClearMarkings(body, childPart);
            anatomy.Parts.Remove(childPart.Part);

            var childrenContainer = _container.EnsureContainer<Container>(organ, SeveredChildrenContainer);
            _container.Insert(child, childrenContainer, force: true);

            Dirty(child, childPart);
            var childEv = new PartSeveredEvent(body, child, childPart.Part);
            RaiseLocalEvent(body, ref childEv);
        }

        RememberSeveredVisual(anatomy, organ, part);

        if (!_container.Remove(organ, bodyComp.Organs, reparent: false))
            return false;

        _relations.Orphan(organ);

        // Damage is moved to the nearest attached parent part, like SS13 transfers a lost limb's
        // damage to the owner. Only when no parent is left does it become unattributed.
        var movedDamage = part.Damage.Clone();
        part.Damage = new DamageSpecifier();

        var parentId = _proto.Index(part.Part).Parent;
        EntityUid? damageTarget = null;
        while (parentId is { } id)
        {
            if (TryGetPart(body, id, out var parentUid))
            {
                damageTarget = parentUid;
                break;
            }

            parentId = _proto.Index(id).Parent;
        }

        if (damageTarget is { } target
            && TryComp<MedicalPartComponent>(target, out var parentPart))
        {
            parentPart.Damage = parentPart.Damage + movedDamage;
            var parentProto = _proto.Index(parentPart.Part);
            parentPart.Integrity = Math.Max(0f, parentProto.MaxIntegrity - parentPart.Damage.GetTotal().Float());
            Dirty(target, parentPart);
        }
        else
        {
            anatomy.Unattributed = anatomy.Unattributed + movedDamage;
            AnatomyData.ClampNonNegative(anatomy.Unattributed);
        }
        part.BleedRate = 0f;
        part.Integrity = 0f;
        part.Severed = true;

        // Read the markings before they are removed from the body.
        SetSeveredColor(body, organ, part);
        ClearMarkings(body, part);

        var direction = GetSeverDirection(body);
        var landing = Transform(body).Coordinates.Offset(direction * 1.1f);
        _transform.SetCoordinates(organ, landing);
        _transform.AttachToGridOrMap(organ);

        var animation = EnsureComp<SeveredLimbAnimationComponent>(organ);
        animation.StartOffset = -direction * 1.1f;
        animation.StartedAt = _timing.CurTime;
        animation.Duration = 0.45f;

        anatomy.Parts.Remove(part.Part);
        Dirty(body, anatomy);
        Dirty(organ, part);

        var severedEv = new PartSeveredEvent(body, organ, part.Part);
        RaiseLocalEvent(body, ref severedEv);
        return true;
    }

    /// <summary>
    ///     Clears a fracture after a bone setter was used.
    /// </summary>
    public bool TryClearFracture(EntityUid body, ProtoId<AnatomyPartPrototype> partId)
    {
        if (!TryGetPart(body, partId, out var organ)
            || !TryComp<MedicalPartComponent>(organ, out var part)
            || !part.Fractured)
            return false;

        part.Fractured = false;
        Dirty(organ, part);
        return true;
    }

    /// <summary>
    ///     Finds an internal organ of the given category inside a part.
    /// </summary>
    public bool TryGetOrganInPart(
        EntityUid body,
        ProtoId<AnatomyPartPrototype> partId,
        ProtoId<OrganCategoryPrototype> category,
        out EntityUid organ)
    {
        organ = default;

        if (!TryGetPart(body, partId, out var partOrgan))
            return false;

        foreach (var child in _relations.AllChildren(partOrgan))
        {
            if (TryComp<OrganComponent>(child, out var comp) && comp.Category == category)
            {
                organ = child;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Removes an internal organ from a part and drops it on the floor.
    /// </summary>
    public bool TryRemoveOrgan(
        EntityUid body,
        ProtoId<AnatomyPartPrototype> partId,
        ProtoId<OrganCategoryPrototype> category,
        out EntityUid organ)
    {
        organ = default;

        if (!TryGetOrganInPart(body, partId, category, out var found))
            return false;

        if (!_container.TryGetContainer(body, BodyComponent.ContainerID, out var container))
            return false;

        if (!_container.Remove(found, container))
            return false;

        _relations.Orphan(found);
        _transform.SetCoordinates(found, Transform(body).Coordinates);
        organ = found;
        return true;
    }

    /// <summary>
    ///     Inserts an internal organ into a part and links it into the organ tree.
    /// </summary>
    public bool TryInsertOrgan(EntityUid body, ProtoId<AnatomyPartPrototype> partId, EntityUid organ)
    {
        if (!TryGetPart(body, partId, out var partOrgan)
            || !TryComp<OrganComponent>(organ, out var organComp)
            || organComp.Body != null)
            return false;

        if (!_container.TryGetContainer(body, BodyComponent.ContainerID, out var container))
            return false;

        if (!_container.Insert(organ, container, force: true))
            return false;

        _relations.Relate(partOrgan, organ);
        return true;
    }

    private void SetSeveredColor(EntityUid body, EntityUid organ, MedicalPartComponent part)
    {
        if (TryComp<VisualOrganComponent>(organ, out var visual))
        {
            part.SeveredColor = visual.Profile.SkinColor;
            return;
        }

        if (part.Part.Id is not ("Tail" or "Wing"))
            return;

        if (!TryGetPart(body, "Torso", out var torso)
            || !TryComp<VisualOrganMarkingsComponent>(torso, out var markings))
            return;

        part.SeveredColor = _visualBody.GetMarkingColor((torso, markings), HumanoidVisualLayers.Tail);
    }

    private Vector2 GetSeverDirection(EntityUid body)
    {
        if (_lastDirections.TryGetValue(body, out var last) && last != Vector2.Zero)
            return last;

        if (TryComp<InputMoverComponent>(body, out var mover) && mover.WishDir != Vector2.Zero)
            return Vector2.Normalize(mover.WishDir);

        var rotation = Transform(body).WorldRotation;
        var vector = rotation.ToVec();
        return vector == Vector2.Zero ? new Vector2(0f, -1f) : vector;
    }

    /// <summary>
    ///     Reattaches a severed organ to a body. The low-level boolean wrapper is kept for callers
    ///     that only need success/failure; surgical code uses <see cref="TryAttachPart"/> to show a
    ///     reason and to avoid changing any state when the reattachment is invalid.
    /// </summary>
    public bool AttachPart(EntityUid body, EntityUid organ, MedicalAnatomyComponent anatomy, MedicalPartComponent part)
    {
        return TryAttachPart(body, organ, anatomy, part, out _) == AttachPartFailure.None;
    }

    /// <summary>
    ///     Validates and reattaches a severed organ. Nothing is modified when validation fails.
    /// </summary>
    public AttachPartFailure TryAttachPart(
        EntityUid body,
        EntityUid organ,
        MedicalAnatomyComponent anatomy,
        MedicalPartComponent part,
        out EntityUid? parent)
    {
        parent = null;

        var failure = CanAttachPart(body, organ, part);
        if (failure != AttachPartFailure.None)
            return failure;

        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return AttachPartFailure.NoBody;

        var proto = _proto.Index(part.Part);
        if (proto.Parent is { } parentPart)
        {
            // A hand cannot be reattached while its arm is missing.
            if (!TryGetPart(body, parentPart, out var parentOrgan))
                return AttachPartFailure.ParentMissing;

            parent = parentOrgan;
        }
        else if (FindOrgan(bodyComp, new ProtoId<OrganCategoryPrototype>("Torso")) is { } torso)
        {
            parent = torso;
        }

        if (!_container.Insert(organ, bodyComp.Organs, containerXform: Transform(body)))
            return AttachPartFailure.InsertFailed;

        if (parent is { } parentUid && HasComp<ParentOrganComponent>(parentUid) && HasComp<ChildOrganComponent>(organ))
            _relations.Relate(parentUid, organ);

        part.Severed = false;
        part.Damage = new DamageSpecifier();
        part.Integrity = proto.MaxIntegrity;
        part.MaxIntegrity = proto.MaxIntegrity;
        part.SeveredColor = null;
        anatomy.SeveredVisuals.Remove(part.Part);
        RemComp<SeveredLimbAnimationComponent>(organ);

        RestoreMarkings(body, part);

        anatomy.Parts[part.Part] = organ;
        Dirty(body, anatomy);
        Dirty(organ, part);

        RestoreSeveredChildren(body, organ, anatomy, bodyComp);

        var attachedEv = new PartAttachedEvent(body, organ, part.Part);
        RaiseLocalEvent(body, ref attachedEv);
        return AttachPartFailure.None;
    }

    /// <summary>
    ///     Returns whether the organ may be attached to this body and slot. Checks the part is
    ///     actually severed, not already in a body, matches the organ category, is supported by
    ///     the body's species and has a present parent part.
    /// </summary>
    public AttachPartFailure CanAttachPart(EntityUid body, EntityUid organ, MedicalPartComponent part)
    {
        if (!part.Severed)
            return AttachPartFailure.NotSevered;

        if (!TryComp<OrganComponent>(organ, out var organComp))
            return AttachPartFailure.WrongCategory;

        if (organComp.Body != null)
            return AttachPartFailure.AlreadyAttached;

        if (!_proto.TryIndex(part.Part, out var proto))
            return AttachPartFailure.WrongCategory;

        if (organComp.Category is { } category && category != proto.Category)
            return AttachPartFailure.WrongCategory;

        if (!TryComp<BodyComponent>(body, out var bodyComp) || bodyComp.Organs == null)
            return AttachPartFailure.NoBody;

        if (!IsPartSupported(body, part.Part))
            return AttachPartFailure.Unsupported;

        if (TryGetPart(body, part.Part, out _))
            return AttachPartFailure.AlreadyPresent;

        if (proto.Parent is { } parentPart && !TryGetPart(body, parentPart, out _))
            return AttachPartFailure.ParentMissing;

        return AttachPartFailure.None;
    }

    private void RestoreSeveredChildren(
        EntityUid body,
        EntityUid parentOrgan,
        MedicalAnatomyComponent anatomy,
        BodyComponent bodyComp)
    {
        if (!_container.TryGetContainer(parentOrgan, SeveredChildrenContainer, out var container)
            || container == null)
            return;

        foreach (var child in container.ContainedEntities.ToList())
        {
            if (!TryComp<MedicalPartComponent>(child, out var childPart))
                continue;

            if (!_container.Remove(child, container, reparent: false))
                continue;

            if (!_container.Insert(child, bodyComp.Organs!, containerXform: Transform(body)))
                continue;

            if (!_relations.AllParents(child).Any(parent => parent.Owner == parentOrgan))
                _relations.Relate(parentOrgan, child);

            var childProto = _proto.Index(childPart.Part);
            childPart.Severed = false;
            childPart.Damage = new DamageSpecifier();
            childPart.Integrity = childProto.MaxIntegrity;
            childPart.MaxIntegrity = childProto.MaxIntegrity;
            childPart.BleedRate = 0f;
            childPart.BleedSuppressed = false;
            childPart.SeveredColor = null;
            anatomy.SeveredVisuals.Remove(childPart.Part);
            RemComp<SeveredLimbAnimationComponent>(child);

            RestoreMarkings(body, childPart);

            anatomy.Parts[childPart.Part] = child;
            Dirty(child, childPart);
            Dirty(body, anatomy);

            var childEv = new PartAttachedEvent(body, child, childPart.Part);
            RaiseLocalEvent(body, ref childEv);
        }
    }

    /// <summary>
    ///     Stores the sprite data the part had while attached. The client uses it to erase the
    ///     clothing that would otherwise float over the missing limb and to list the limb as
    ///     missing without depending on the severed organ being inside its PVS.
    /// </summary>
    private void RememberSeveredVisual(MedicalAnatomyComponent anatomy, EntityUid organ, MedicalPartComponent part)
    {
        if (!TryComp<VisualOrganComponent>(organ, out var visual))
        {
            anatomy.SeveredVisuals.Remove(part.Part);
            return;
        }

        var data = visual.Data;
        anatomy.SeveredVisuals[part.Part] = new PrototypeLayerData
        {
            Shader = data.Shader,
            TexturePath = data.TexturePath,
            RsiPath = data.RsiPath,
            State = data.State,
            Scale = data.Scale,
            Rotation = data.Rotation,
            Offset = data.Offset,
            Visible = data.Visible,
            Color = data.Color,
            MapKeys = data.MapKeys,
            RenderingStrategy = data.RenderingStrategy,
            Cycle = data.Cycle,
            Loop = data.Loop,
        };
    }

    private void ClearMarkings(EntityUid body, MedicalPartComponent part)
    {
        var proto = _proto.Index(part.Part);
        if (proto.MarkingLayer is not { } layer)
            return;

        if (!TryComp<VisualBodyComponent>(body, out var visualBody))
            return;

        if (!_visualBody.TryGatherMarkingsData((body, visualBody), new HashSet<HumanoidVisualLayers> { layer },
                out _, out _, out var applied))
            return;

        var torso = "Torso";
        if (!applied.TryGetValue(new ProtoId<OrganCategoryPrototype>(torso), out var layers) || !layers.TryGetValue(layer, out var markings))
            return;

        part.SeveredMarkings[layer] = new List<Marking>(markings);
        _visualBody.ApplyMarkings(body, new()
        {
            { new ProtoId<OrganCategoryPrototype>(torso), new() { { layer, new List<Marking>() } } },
        });
    }

    private void RestoreMarkings(EntityUid body, MedicalPartComponent part)
    {
        if (part.SeveredMarkings.Count == 0)
            return;

        var layers = new Dictionary<HumanoidVisualLayers, List<Marking>>(part.SeveredMarkings);
        part.SeveredMarkings.Clear();
        _visualBody.ApplyMarkings(body, new()
        {
            { new ProtoId<OrganCategoryPrototype>("Torso"), layers },
        });
    }
}
