using System.Linq;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Standing;
using Content.Server._VanGuard.Blood;
using Content.Shared._VanGuard.Medicine.Surgery;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.Damage.Prototypes;
using Content.Server.Chat.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Medicine.Surgery;

/// <summary>
///     Server-authoritative surgical operations.
/// </summary>
/// <remarks>
///     A procedure is a list of steps; a step is a do-after that applies data driven effects.
///     The session owns the progress, while physical surgical states live on
///     <see cref="MedicalPartComponent.SurgeryState"/>. Everything the client sends is validated
///     again here: the patient, the part, the states, the held tool and the distance.
/// </remarks>
public sealed partial class SurgerySystem : EntitySystem
{
    [Dependency] private Anatomy.AnatomySystem _anatomy = default!;
    [Dependency] private Anatomy.AnatomyDamageSystem _anatomyDamage = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private BloodSplatSystem _splats = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedicalAnatomyComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<VGSurgeryToolComponent, AfterInteractEvent>(OnToolUsedOnPatient);
        SubscribeLocalEvent<MedicalAnatomyComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<MedicalAnatomyComponent, SurgeryPerformMessage>(OnPerform);
        SubscribeLocalEvent<MedicalAnatomyComponent, SurgeryDoAfterEvent>(OnStepDoAfter);

        _anatomy.PartSevered += OnPartSevered;
        _anatomy.PartAttached += OnPartAttached;
    }

    private void OnToolUsedOnPatient(Entity<VGSurgeryToolComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.CanReach || args.Target is not { } target || !HasComp<MedicalAnatomyComponent>(target))
            return;

        if (!_anatomy.EnsureAnatomy(target, out _) || !_interaction.InRangeUnobstructed(args.User, target, popup: true))
            return;

        _ui.TryOpenUi(target, SurgeryUiKey.Key, args.User);
        args.Handled = true;
    }

    private void OnGetVerbs(Entity<MedicalAnatomyComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        EntityUid? used = args.Using;
        if (used == null || !HasComp<VGSurgeryToolComponent>(used))
        {
            if (_hands.TryGetActiveItem(args.User, out var held) && HasComp<VGSurgeryToolComponent>(held))
                used = held;
            else if (!IsPatientLying(ent.Owner))
                return;
        }

        if (!_anatomy.EnsureAnatomy(ent, out _))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("vg-surgery-verb"),
            Icon = new SpriteSpecifier.EntityPrototype(new EntProtoId("Scalpel")),
            Act = () =>
            {
                if (!_interaction.InRangeUnobstructed(user, ent.Owner, popup: true))
                    return;

                _ui.TryOpenUi(ent.Owner, SurgeryUiKey.Key, user);
            },
        });
    }

    private void OnUiOpened(Entity<MedicalAnatomyComponent> ent, ref BoundUIOpenedEvent args)
    {
        SendState(ent, args.Actor);
    }

    private void OnPartSevered(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (!TryComp<MedicalAnatomyComponent>(body, out var anatomy))
            return;

        RefreshOpenUis((body, anatomy));
    }

    private void OnPartAttached(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (TryComp<MedicalAnatomyComponent>(body, out var anatomy))
            RefreshOpenUis((body, anatomy));
    }

    private void OnPerform(Entity<MedicalAnatomyComponent> ent, ref SurgeryPerformMessage args)
    {
        var user = args.Actor;
        if (!Exists(user) || !_anatomy.EnsureAnatomy(ent, out var anatomy))
            return;

        if (!_ui.IsUiOpen(ent.Owner, SurgeryUiKey.Key, user) || !_blocker.CanInteract(user, ent))
            return;

        if (!IsInRange(user, ent))
            return;

        if (!IsPatientLying(ent))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-need-lying"), ent, user);
            return;
        }

        if (!_proto.TryIndex<AnatomyPartPrototype>(args.Part, out var part)
            || !_proto.TryIndex<SurgeryProcedurePrototype>(args.Procedure, out var procedure)
            || args.StepIndex < 0
            || args.StepIndex >= procedure.Steps.Count
            || !_proto.TryIndex(procedure.Steps[args.StepIndex], out var step))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        if (!ProcedureAllowed(ent, anatomy, part, procedure, user, out var organ))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        if (organ is { } organUid && TryComp<MedicalPartComponent>(organUid, out var partComp)
            && (!StatesValid(partComp, step)
                || (step.Repeatable && !StepStillNeeded(ent.Owner, part, step))))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        if (!TryGetTool(user, step.Tool, out var tool) || !AttachStepHeldLimbValid(user, step))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-need-tool"), ent, user);
            return;
        }

        if (!TryStartStepDoAfter(ent, user, args.Part, args.Procedure, args.StepIndex, step, tool))
            return;

        _popup.PopupEntity(Loc.GetString("vg-surgery-start", ("step", Loc.GetString(step.Name))), ent, user);
    }

    private bool ProcedureAllowed(
        EntityUid body,
        MedicalAnatomyComponent anatomy,
        AnatomyPartPrototype part,
        SurgeryProcedurePrototype procedure,
        EntityUid user,
        out EntityUid? organ)
    {
        organ = null;
        if (procedure.TargetParts.Count > 0 && !procedure.TargetParts.Contains(part.ID))
            return false;

        var attached = _anatomy.TryGetPart(body, part.ID, out var organUid);
        if (attached)
        {
            if (procedure.RequiresSevered)
                return false;

            organ = organUid;
        }
        else
        {
            if (!procedure.RequiresSevered || procedure.RequiresAttached)
                return false;

            // A human cannot have a tail attached just because the surgeon holds one.
            if (!_anatomy.IsPartSupported(body, part.ID))
                return false;
        }

        if (procedure.RequiresFractured
            && (!TryComp<MedicalPartComponent>(organ, out var fracturedPart) || !fracturedPart.Fractured))
            return false;

        if (procedure.RequiresDamaged
            && (!TryComp<MedicalPartComponent>(organ, out var damagedPart) || damagedPart.Damage.GetTotal() <= 0))
            return false;

        if (procedure.RequiresBleeding
            && (!TryComp<MedicalPartComponent>(organ, out var bleedingPart)
                || bleedingPart.BleedRate <= 0f
                || bleedingPart.BleedSuppressed))
            return false;

        if (procedure.RequiresAnyPartDamaged && !AnyPartDamaged(body))
            return false;

        if (procedure.RequiredDamageGroup is { } requiredGroup)
        {
            if (procedure.RequiresAnyPartDamaged)
            {
                if (!AnyPartHasDamageGroup(body, requiredGroup))
                    return false;
            }
            else if (!TryComp<MedicalPartComponent>(organ, out var groupPart)
                     || !PartHasDamageGroup(groupPart, requiredGroup))
            {
                return false;
            }
        }

        if (procedure.AttachPart is { } attachId)
        {
            if (_anatomy.TryGetPart(body, attachId, out _)
                || !_anatomy.IsPartSupported(body, attachId))
                return false;
        }

        if (procedure.OrganCategory is { } category)
        {
            if (procedure.RequiresOrganPresent
                && !_anatomy.TryGetOrganInPart(body, part.ID, category, out _))
                return false;

            if (procedure.RequiresHeldOrgan && !TryGetHeldOrganOfCategory(user, category, out _))
                return false;
        }

        return true;
    }

    private bool StatesValid(MedicalPartComponent part, SurgeryStepPrototype step)
    {
        if (step.RequiredStates != SurgeryStateFlags.None
            && (part.SurgeryState & step.RequiredStates) != step.RequiredStates)
            return false;

        if (step.BlockedStates != SurgeryStateFlags.None
            && (part.SurgeryState & step.BlockedStates) != 0)
            return false;

        return true;
    }

    private void OnStepDoAfter(Entity<MedicalAnatomyComponent> ent, ref SurgeryDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        var user = args.User;
        if (!_blocker.CanInteract(user, ent) || !IsInRange(user, ent) || !IsPatientLying(ent)
            || !_anatomy.EnsureAnatomy(ent, out var anatomy))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-interrupted"), ent, user);
            return;
        }

        if (!_proto.TryIndex<AnatomyPartPrototype>(args.Part, out var part)
            || !_proto.TryIndex<SurgeryProcedurePrototype>(args.Procedure, out var procedure)
            || args.StepIndex < 0
            || args.StepIndex >= procedure.Steps.Count
            || !_proto.TryIndex(procedure.Steps[args.StepIndex], out var step))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        if (!ProcedureAllowed(ent, anatomy, part, procedure, user, out var organ))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        if (!TryGetTool(user, step.Tool, out var tool) || args.Used != tool || !AttachStepHeldLimbValid(user, step))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-need-tool"), ent, user);
            return;
        }

        if (organ is { } organUid && TryComp<MedicalPartComponent>(organUid, out var partComp)
            && (!StatesValid(partComp, step)
                || (step.Repeatable && !StepStillNeeded(ent.Owner, part, step))))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        args.Handled = true;

        ApplyEffects(ent, anatomy, part, step, organ, user, args.Used);
        ApplySurgeryConsequences(ent, part, user);

        if (args.Used is { } usedTool
            && TryComp<VGSurgeryToolComponent>(usedTool, out var usedToolComp)
            && usedToolComp.EndSound is { } endSound)
            _audio.PlayPvs(endSound, ent);

        _popup.PopupEntity(Loc.GetString("vg-surgery-step-done", ("step", Loc.GetString(step.Name))), ent, user);

        if (step.Repeatable
            && StepStillNeeded(ent.Owner, part, step)
            && TryGetTool(user, step.Tool, out var repeatTool)
            && TryStartStepDoAfter(ent, user, args.Part, args.Procedure, args.StepIndex, step, repeatTool))
            return;

        UpdateUi(ent, user);
    }

    private bool AttachStepHeldLimbValid(EntityUid user, SurgeryStepPrototype step)
    {
        foreach (var effectId in step.Effects)
        {
            if (!_proto.TryIndex(effectId, out var effect)
                || effect.Kind != SurgeryEffectKind.AttachLimb
                || effect.AttachPart is not { } attachId)
                continue;

            return TryGetHeldOrganOfCategory(user, _proto.Index(attachId).Category, out _);
        }

        return true;
    }

    private bool TryStartStepDoAfter(
        Entity<MedicalAnatomyComponent> ent,
        EntityUid user,
        string partId,
        string procedureId,
        int stepIndex,
        SurgeryStepPrototype step,
        EntityUid tool)
    {
        var speed = TryComp<VGSurgeryToolComponent>(tool, out var toolSpeed) ? toolSpeed.Speed : 1f;
        var duration = TimeSpan.FromSeconds(step.Duration * Math.Max(0.1f, speed));
        var doAfter = new DoAfterArgs(EntityManager, user, duration,
            new SurgeryDoAfterEvent
            {
                Part = partId,
                Procedure = procedureId,
                StepIndex = stepIndex,
            }, ent, target: ent, used: tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 2f,
            DuplicateCondition = DuplicateConditions.SameEvent,
            CancelDuplicate = true,
        };

        if (TryComp<VGSurgeryToolComponent>(tool, out var toolComp) && toolComp.StartSound is { } startSound)
            _audio.PlayPvs(startSound, ent);

        return _doAfter.TryStartDoAfter(doAfter);
    }

    private void ApplyEffects(
        Entity<MedicalAnatomyComponent> ent,
        MedicalAnatomyComponent anatomy,
        AnatomyPartPrototype part,
        SurgeryStepPrototype step,
        EntityUid? organ,
        EntityUid user,
        EntityUid? tool)
    {
        foreach (var effectId in step.Effects)
        {
            if (!_proto.TryIndex(effectId, out var effect))
                continue;

            if (!_anatomy.TryGetPart(ent, part.ID, out var currentOrgan))
                currentOrgan = default;

            MedicalPartComponent? partComp = null;
            if (currentOrgan != default)
                TryComp(currentOrgan, out partComp);

            var hasOrgan = partComp != null;

            switch (effect.Kind)
            {
                case SurgeryEffectKind.SetStates:
                    if (!hasOrgan)
                        break;
                    partComp!.SurgeryState |= effect.AddStates;
                    partComp.SurgeryState &= ~effect.RemoveStates;
                    Dirty(currentOrgan, partComp);
                    break;

                case SurgeryEffectKind.StopBleeding:
                    if (effect.AllParts)
                    {
                        foreach (var (_, partOrgan, partState) in _anatomy.EnumerateParts(ent))
                        {
                            partState.BleedRate = 0f;
                            partState.BleedSuppressed = true;
                            Dirty(partOrgan, partState);
                        }

                        break;
                    }

                    if (!hasOrgan)
                        break;

                    partComp!.BleedRate = 0f;
                    partComp.BleedSuppressed = true;
                    Dirty(currentOrgan, partComp);
                    break;

                case SurgeryEffectKind.TendWounds:
                    if (effect.Damage.Empty)
                        break;

                    if (effect.AllParts)
                        _anatomyDamage.TryHealAllParts(ent, effect.Damage);
                    else
                        _anatomyDamage.TryChangePartDamage(ent, part.ID, effect.Damage, user);
                    break;

                case SurgeryEffectKind.Damage:
                    if (!effect.Damage.Empty)
                        _anatomyDamage.TryChangePartDamage(ent, part.ID, effect.Damage, user);
                    break;

                case SurgeryEffectKind.SeverPart:
                    if (hasOrgan)
                        _anatomy.SeverPart(ent, currentOrgan, anatomy, partComp!);
                    break;

                case SurgeryEffectKind.Bleed:
                    if (hasOrgan)
                    {
                        partComp!.BleedRate += effect.BleedAmount;
                        partComp.BleedSuppressed = false;
                        Dirty(currentOrgan, partComp);
                    }

                    if (effect.BleedAmount > 0f)
                        _splats.TrySplatter(ent, Math.Max(1f, effect.BleedAmount / 2f), user);

                    if (tool is { } usedTool)
                        _splats.TryContaminateItem(ent, usedTool);

                    if (effect.BleedAmount >= 4f)
                        _splats.SpillBloodAt(ent, effect.BleedAmount);

                    break;

                case SurgeryEffectKind.BloodLoss:
                    if (effect.BleedAmount > 0f && TryComp<BloodstreamComponent>(ent, out var patientBlood))
                        _bloodstream.TryBleedOut((ent.Owner, patientBlood), FixedPoint2.New(effect.BleedAmount));

                    break;

                case SurgeryEffectKind.SetFracture:
                    _anatomy.TryClearFracture(ent, part.ID);
                    break;

                case SurgeryEffectKind.RemoveOrgan:
                    if (effect.Organ is { } removedCategory)
                    {
                        _anatomy.TryRemoveOrgan(ent, part.ID, removedCategory, out var removed);
                        _splats.TrySplatter(ent, 2f, user);
                        if (removed != default)
                            _splats.TryContaminateItem(ent, removed);
                    }

                    break;

                case SurgeryEffectKind.InsertOrgan:
                    if (effect.Organ is { } insertedCategory
                        && TryGetHeldOrganOfCategory(user, insertedCategory, out var heldOrgan))
                    {
                        _hands.TryDrop(user, heldOrgan, checkActionBlocker: false);
                        if (!_anatomy.TryInsertOrgan(ent, part.ID, heldOrgan))
                            _popup.PopupEntity(Loc.GetString("vg-surgery-insert-failed"), ent, user);
                    }

                    break;

                case SurgeryEffectKind.AttachLimb:
                    if (effect.AttachPart is { } attachId)
                    {
                        var attachProto = _proto.Index(attachId);
                        if (TryGetHeldOrganOfCategory(user, attachProto.Category, out var limb))
                        {
                            var heldPart = EnsureComp<MedicalPartComponent>(limb);
                            heldPart.Part = attachProto.ID;
                            heldPart.Severed = true;
                            _hands.TryDrop(user, limb, checkActionBlocker: false);
                            _anatomy.AttachPart(ent, limb, anatomy, heldPart);
                        }
                    }
                    break;

            }
        }
    }

    private bool IsAnesthetized(EntityUid patient)
    {
        return HasComp<SleepingComponent>(patient)
               || HasComp<ForcedSleepingStatusEffectComponent>(patient)
               || _mobState.IsIncapacitated(patient);
    }

    private void ApplySurgeryConsequences(Entity<MedicalAnatomyComponent> ent, AnatomyPartPrototype part, EntityUid user)
    {
        if (!IsAnesthetized(ent.Owner))
        {
            _chat.TryEmoteWithChat(ent.Owner, "Scream", ignoreActionBlocker: true);
            _popup.PopupEntity(Loc.GetString("vg-surgery-awake"), ent, user);
        }

        var hasGloves = _inventory.TryGetSlotEntity(user, "gloves", out _);
        var hasMask = _inventory.TryGetSlotEntity(user, "mask", out _);
        if (hasGloves && hasMask)
            return;

        var toxin = FixedPoint2.New((hasGloves ? 0 : 1) + (hasMask ? 0 : 1));
        var toxinType = new ProtoId<DamageTypePrototype>("Poison");
        var damage = new DamageSpecifier(_proto.Index(toxinType), toxin);
        _damageable.TryChangeDamage(ent.Owner, damage, ignoreResistances: true, origin: user);
        _popup.PopupEntity(Loc.GetString("vg-surgery-unsterile"), ent, user);

        if (_anatomy.TryGetPart(ent.Owner, part.ID, out var organ) && TryComp<MedicalPartComponent>(organ, out var partComp))
        {
            partComp.BleedRate += 0.5f;
            Dirty(organ, partComp);
        }
    }

    private bool TryGetTool(EntityUid user, ProtoId<SurgeryToolKindPrototype>? required, out EntityUid tool)
    {
        tool = default;
        if (!_hands.TryGetActiveItem(user, out var held) || held is not { } heldUid)
            return false;

        if (!TryComp<VGSurgeryToolComponent>(heldUid, out var toolComp))
            return false;

        if (required is { } kind && toolComp.Kind != kind)
            return false;

        tool = heldUid;
        return true;
    }

    private bool TryGetHeldOrganOfCategory(EntityUid user, ProtoId<OrganCategoryPrototype> category, out EntityUid organ)
    {
        organ = default;
        if (!_hands.TryGetActiveItem(user, out var held) || held is not { } heldUid)
            return false;

        if (!TryComp<OrganComponent>(heldUid, out var organComp) || organComp.Category != category)
            return false;

        organ = heldUid;
        return true;
    }

    private bool IsPatientLying(EntityUid body)
    {
        if (TryComp<BuckleComponent>(body, out var buckle) && buckle.Buckled)
            return true;

        return !TryComp<StandingStateComponent>(body, out _) || _standing.IsDown(body);
    }

    private bool IsInRange(EntityUid user, EntityUid body)
    {
        return _interaction.InRangeUnobstructed(user, body, popup: true);
    }

    private bool PartHasDamageGroup(MedicalPartComponent part, ProtoId<DamageGroupPrototype> groupId)
    {
        if (!_proto.TryIndex(groupId, out DamageGroupPrototype? group))
            return false;

        foreach (var type in group.DamageTypes)
        {
            if (part.Damage.DamageDict.GetValueOrDefault(type) > 0)
                return true;
        }

        return false;
    }

    private bool AnyPartHasDamageGroup(EntityUid body, ProtoId<DamageGroupPrototype> groupId)
    {
        foreach (var (_, _, part) in _anatomy.EnumerateParts(body))
        {
            if (PartHasDamageGroup(part, groupId))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     True while a repeatable step still has a healing effect with work left to do.
    /// </summary>
    private bool StepStillNeeded(EntityUid body, AnatomyPartPrototype partProto, SurgeryStepPrototype step)
    {
        var hasTend = false;

        foreach (var effectId in step.Effects)
        {
            if (!_proto.TryIndex(effectId, out var effect) || effect.Kind != SurgeryEffectKind.TendWounds)
                continue;

            hasTend = true;

            if (effect.AllParts)
            {
                foreach (var (_, _, part) in _anatomy.EnumerateParts(body))
                {
                    if (HasTendableDamage(part.Damage, effect.Damage))
                        return true;
                }
            }
            else if (_anatomy.TryGetPart(body, partProto.ID, out var organ)
                     && TryComp<MedicalPartComponent>(organ, out var part)
                     && HasTendableDamage(part.Damage, effect.Damage))
            {
                return true;
            }
        }

        return !hasTend;
    }

    private static bool HasTendableDamage(DamageSpecifier damage, DamageSpecifier heal)
    {
        foreach (var (type, value) in heal.DamageDict)
        {
            if (value < 0 && damage.DamageDict.GetValueOrDefault(type) > 0)
                return true;
        }

        return false;
    }

    private bool AnyPartDamaged(EntityUid body)
    {
        foreach (var (_, _, part) in _anatomy.EnumerateParts(body))
        {
            if (part.Damage.GetTotal() > 0)
                return true;
        }

        return false;
    }

    public int GetNextStep(MedicalPartComponent part, SurgeryProcedurePrototype procedure)
    {
        return GetNextStep(part, procedure, default, _proto.Index(part.Part));
    }

    public int GetNextStep(MedicalPartComponent part, SurgeryProcedurePrototype procedure, EntityUid body, AnatomyPartPrototype partProto)
    {
        for (var i = 0; i < procedure.Steps.Count; i++)
        {
            if (!_proto.TryIndex(procedure.Steps[i], out var step) || !StatesValid(part, step))
                continue;

            if (step.Repeatable && !StepStillNeeded(body, partProto, step))
                continue;

            return i;
        }

        return -1;
    }

    private List<SurgeryPartEntry> BuildState(EntityUid body, EntityUid user)
    {
        var parts = new List<SurgeryPartEntry>();

        if (!_anatomy.EnsureAnatomy(body, out _))
            return parts;

        foreach (var part in _proto.EnumeratePrototypes<AnatomyPartPrototype>().OrderBy(p => p.ID))
        {
            var present = _anatomy.TryGetPart(body, part.ID, out var organ);
            var supported = present || _anatomy.IsPartSupported(body, part.ID);
            if (!supported)
                continue;

            var health = 0f;
            var bleeding = false;
            MedicalPartComponent? partComp = null;
            if (present && TryComp<MedicalPartComponent>(organ, out partComp))
            {
                health = partComp.MaxIntegrity > 0f ? partComp.Integrity / partComp.MaxIntegrity : 0f;
                bleeding = partComp.BleedRate > 0f && !partComp.BleedSuppressed;
            }

            var procedures = new List<string>();
            var nextSteps = new Dictionary<string, int>();

            foreach (var procedure in _proto.EnumeratePrototypes<SurgeryProcedurePrototype>().OrderBy(p => p.Priority))
            {
                if (procedure.TargetParts.Count > 0 && !procedure.TargetParts.Contains(part.ID))
                    continue;

                if (present)
                {
                    if (procedure.RequiresSevered)
                        continue;

                    if (procedure.RequiresBleeding
                        && (partComp == null || partComp.BleedRate <= 0f || partComp.BleedSuppressed))
                        continue;

                    if (procedure.RequiresFractured && (partComp == null || !partComp.Fractured))
                        continue;

                    if (procedure.RequiresDamaged
                        && (partComp == null || partComp.Damage.GetTotal() <= 0))
                        continue;

                    if (procedure.RequiresAnyPartDamaged && !AnyPartDamaged(body))
                        continue;

                    if (procedure.RequiredDamageGroup is { } requiredGroup)
                    {
                        if (procedure.RequiresAnyPartDamaged)
                        {
                            if (!AnyPartHasDamageGroup(body, requiredGroup))
                                continue;
                        }
                        else if (partComp == null || !PartHasDamageGroup(partComp, requiredGroup))
                        {
                            continue;
                        }
                    }

                    if (procedure.AttachPart is { } attachId)
                    {
                        if (_anatomy.TryGetPart(body, attachId, out _)
                            || !_anatomy.IsPartSupported(body, attachId))
                            continue;
                    }

                    if (partComp != null)
                    {
                        var next = GetNextStep(partComp, procedure, body, part);
                        if (next < 0)
                            continue;

                        nextSteps[procedure.ID] = next;
                    }
                    else
                    {
                        nextSteps[procedure.ID] = 0;
                    }

                    if (procedure.OrganCategory is { } category)
                    {
                        if (procedure.RequiresOrganPresent
                            && !_anatomy.TryGetOrganInPart(body, part.ID, category, out _))
                            continue;

                        if (procedure.RequiresHeldOrgan
                            && !TryGetHeldOrganOfCategory(user, category, out _))
                            continue;
                    }
                }
                else
                {
                    if (!procedure.RequiresSevered || procedure.RequiresAttached)
                        continue;

                }

                procedures.Add(procedure.ID);
            }

            if (procedures.Count == 0)
                continue;

            parts.Add(new SurgeryPartEntry(part.ID, present, !present, health, bleeding,
                _anatomy.GetDollState(body, part.ID), part.DollLayer, part.ExtraDollStates, procedures,
                partComp?.SurgeryState ?? SurgeryStateFlags.None, partComp?.Fractured ?? false, nextSteps));
        }

        return parts;
    }

    private void SendState(EntityUid body, EntityUid user)
    {
        _ui.SetUiState(body, SurgeryUiKey.Key, new SurgeryBuiState(BuildState(body, user), IsAnesthetized(body)));
    }

    private void UpdateUi(EntityUid body, EntityUid user)
    {
        if (!_ui.IsUiOpen(body, SurgeryUiKey.Key, user))
            return;

        SendState(body, user);
    }

    private void RefreshOpenUis(Entity<MedicalAnatomyComponent> ent)
    {
        if (!HasComp<UserInterfaceComponent>(ent))
            return;

        foreach (var actor in _ui.GetActors((ent.Owner, (UserInterfaceComponent?) null), SurgeryUiKey.Key))
            SendState(ent, actor);
    }
}
