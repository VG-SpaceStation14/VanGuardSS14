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

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedicalAnatomyComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<VGSurgeryToolComponent, AfterInteractEvent>(OnToolUsedOnPatient);
        SubscribeLocalEvent<MedicalAnatomyComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<MedicalAnatomyComponent, SurgeryPerformMessage>(OnPerform);
        SubscribeLocalEvent<MedicalAnatomyComponent, SurgeryDoAfterEvent>(OnStepDoAfter);
        SubscribeLocalEvent<SurgerySessionComponent, ComponentShutdown>(OnSessionShutdown);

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

        CancelSession((body, anatomy), null);
        RefreshOpenUis((body, anatomy));
    }

    private void OnPartAttached(EntityUid body, ProtoId<AnatomyPartPrototype> part)
    {
        if (TryComp<MedicalAnatomyComponent>(body, out var anatomy))
            RefreshOpenUis((body, anatomy));
    }

    private void OnSessionShutdown(Entity<SurgerySessionComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<MedicalAnatomyComponent>(ent, out var anatomy))
            RefreshOpenUis((ent.Owner, anatomy));
    }

    private void OnPerform(Entity<MedicalAnatomyComponent> ent, ref SurgeryPerformMessage args)
    {
        var user = args.Actor;
        if (!Exists(user) || !_anatomy.EnsureAnatomy(ent, out var anatomy))
            return;

        if (!_ui.IsUiOpen(ent.Owner, SurgeryUiKey.Key, user) || !_blocker.CanInteract(user, ent))
            return;

        if (TryComp<SurgerySessionComponent>(ent, out var staleSession)
            && staleSession.Surgeon is { } staleSurgeon
            && !Exists(staleSurgeon))
        {
            RemComp<SurgerySessionComponent>(ent);
        }

        if (!IsInRange(user, ent))
            return;

        if (!IsPatientLying(ent))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-need-lying"), ent, user);
            return;
        }

        if (!_proto.TryIndex<AnatomyPartPrototype>(args.Part, out var partProto)
            || !_proto.TryIndex<SurgeryProcedurePrototype>(args.Procedure, out var procedure))
            return;

        if (!ProcedureAllowed(ent, anatomy, partProto, procedure, user, out var organ))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
            return;
        }

        SurgerySessionComponent session;
        if (TryComp<SurgerySessionComponent>(ent, out var existing))
        {
            // The surgeon must be able to switch tools between steps and resume the same operation.
            if (existing.Surgeon != user || existing.Part != partProto.ID || existing.Procedure != procedure.ID)
            {
                _popup.PopupEntity(Loc.GetString("vg-surgery-invalid"), ent, user);
                return;
            }

            session = existing;
        }
        else
        {
            session = EnsureComp<SurgerySessionComponent>(ent);
            session.Surgeon = user;
            session.Part = partProto.ID;
            session.Procedure = procedure.ID;
            session.StepIndex = 0;
            session.StartedAt = _timing.CurTime;
        }

        if (!StartStep(ent, anatomy, session, procedure, partProto, organ, user))
        {
            _popup.PopupEntity(Loc.GetString("vg-surgery-need-tool"), ent, user);
            UpdateUi(ent, user);
            return;
        }

        UpdateUi(ent, user);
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

        if (procedure.RequiresHeldPart && !TryGetHeldOrgan(user, part, out _))
            return false;

        if (procedure.RequiresHeldPart && part.Parent is { } parentPart
            && !_anatomy.TryGetPart(body, parentPart, out _))
            return false;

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

    private bool StartStep(
        Entity<MedicalAnatomyComponent> ent,
        MedicalAnatomyComponent anatomy,
        SurgerySessionComponent session,
        SurgeryProcedurePrototype procedure,
        AnatomyPartPrototype part,
        EntityUid? organ,
        EntityUid user)
    {
        if (session.StepIndex >= procedure.Steps.Count)
        {
            CompleteSession(ent, procedure);
            return true;
        }

        if (!_proto.TryIndex(procedure.Steps[session.StepIndex], out var step))
        {
            CancelSession(ent, user);
            return false;
        }

        if (organ is { } organUid && TryComp<MedicalPartComponent>(organUid, out var partComp))
        {
            if (!StatesValid(partComp, step))
            {
                CancelSession(ent, user);
                return false;
            }
        }

        if (!TryGetTool(user, step.Tool, out var tool))
            return false;

        var toolComp = Comp<VGSurgeryToolComponent>(tool);
        var duration = TimeSpan.FromSeconds(step.Duration * Math.Max(0.1f, toolComp.Speed));

        var doAfter = new DoAfterArgs(EntityManager, user, duration, new SurgeryDoAfterEvent(), ent, target: ent, used: tool)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 2f,
            DuplicateCondition = DuplicateConditions.SameEvent,
            CancelDuplicate = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return false;

        _popup.PopupEntity(Loc.GetString("vg-surgery-start", ("step", Loc.GetString(step.Name))), ent, user);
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
        if (!TryComp<SurgerySessionComponent>(ent, out var session))
            return;

        var surgeon = session.Surgeon;
        if (surgeon is not { } user || args.User != user)
            return;

        if (args.Cancelled || args.Handled)
        {
            CancelSession(ent, user);
            UpdateUi(ent, user);
            return;
        }

        if (!_blocker.CanInteract(user, ent) || !IsInRange(user, ent) || !IsPatientLying(ent)
            || !_anatomy.EnsureAnatomy(ent, out var anatomy))
        {
            CancelSession(ent, user);
            return;
        }

        if (!_proto.TryIndex(session.Procedure, out var procedure)
            || !_proto.TryIndex(session.Part, out var part)
            || session.StepIndex >= procedure.Steps.Count
            || !_proto.TryIndex(procedure.Steps[session.StepIndex], out var step))
        {
            CancelSession(ent, user);
            return;
        }

        if (!ProcedureAllowed(ent, anatomy, part, procedure, user, out var organ))
        {
            CancelSession(ent, user);
            return;
        }

        if (!TryGetTool(user, step.Tool, out var tool) || args.Used != tool)
        {
            CancelSession(ent, user);
            return;
        }

        if (organ is { } organUid && TryComp<MedicalPartComponent>(organUid, out var partComp) && !StatesValid(partComp, step))
        {
            CancelSession(ent, user);
            return;
        }

        args.Handled = true;

        ApplyEffects(ent, anatomy, part, step, organ, user, args.Used);
        ApplySurgeryConsequences(ent, part, user);
        _popup.PopupEntity(Loc.GetString("vg-surgery-step-done", ("step", Loc.GetString(step.Name))), ent, user);

        session.StepIndex++;

        if (session.StepIndex >= procedure.Steps.Count)
        {
            CompleteSession(ent, procedure);
            UpdateUi(ent, user);
            return;
        }

        _anatomy.TryGetPart(ent, part.ID, out var nextOrgan);
        if (!StartStep(ent, anatomy, session, procedure, part,
                nextOrgan == default ? null : nextOrgan, user))
            _popup.PopupEntity(Loc.GetString("vg-surgery-need-tool"), ent, user);

        UpdateUi(ent, user);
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
                    if (!hasOrgan)
                        break;
                    partComp!.BleedRate = 0f;
                    partComp.BleedSuppressed = true;
                    Dirty(currentOrgan, partComp);
                    break;

                case SurgeryEffectKind.TendWounds:
                    if (!effect.Damage.Empty)
                        _anatomyDamage.TryChangePartDamage(ent, part.ID, -effect.Damage, user);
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

                case SurgeryEffectKind.AttachPart:
                    if (TryGetHeldOrgan(user, part, out var held))
                    {
                        var heldPart = EnsureComp<MedicalPartComponent>(held);
                        heldPart.Part = part.ID;
                        heldPart.Severed = true;
                        _hands.TryDrop(user, held, checkActionBlocker: false);
                        _anatomy.AttachPart(ent, held, anatomy, heldPart);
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
            _chat.TrySendInGameICMessage(ent.Owner, Loc.GetString("vg-surgery-scream"), InGameICChatType.Emote, false);
            _popup.PopupEntity(Loc.GetString("vg-surgery-awake"), ent, user);
        }

        var hasGloves = _inventory.TryGetSlotEntity(user, "gloves", out _);
        var hasMask = _inventory.TryGetSlotEntity(user, "mask", out _);
        if (hasGloves && hasMask)
            return;

        var toxin = FixedPoint2.New((hasGloves ? 0 : 1) + (hasMask ? 0 : 1));
        var toxinType = new ProtoId<DamageTypePrototype>("Toxin");
        var damage = new DamageSpecifier(_proto.Index(toxinType), toxin);
        _damageable.TryChangeDamage(ent.Owner, damage, ignoreResistances: true, origin: user);
        _popup.PopupEntity(Loc.GetString("vg-surgery-unsterile"), ent, user);

        if (_anatomy.TryGetPart(ent.Owner, part.ID, out var organ) && TryComp<MedicalPartComponent>(organ, out var partComp))
        {
            partComp.BleedRate += 0.5f;
            Dirty(organ, partComp);
        }
    }

    private void CompleteSession(Entity<MedicalAnatomyComponent> ent, SurgeryProcedurePrototype procedure)
    {
        if (TryComp<SurgerySessionComponent>(ent, out var session) && session.Surgeon is { } user)
            _popup.PopupEntity(Loc.GetString("vg-surgery-complete", ("procedure", Loc.GetString(procedure.Name))), ent, user);

        RemComp<SurgerySessionComponent>(ent);
    }

    private void CancelSession(Entity<MedicalAnatomyComponent> ent, EntityUid? user)
    {
        if (!TryComp<SurgerySessionComponent>(ent, out var session))
            return;

        if (user is { } actor && session.Surgeon == actor)
            _popup.PopupEntity(Loc.GetString("vg-surgery-cancelled"), ent, actor);

        RemComp<SurgerySessionComponent>(ent);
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

    private bool TryGetHeldOrgan(EntityUid user, AnatomyPartPrototype part, out EntityUid organ)
    {
        organ = default;
        if (!_hands.TryGetActiveItem(user, out var held) || held is not { } heldUid)
            return false;

        if (!TryComp<Content.Shared.Body.OrganComponent>(heldUid, out var organComp))
            return false;

        if (organComp.Category != part.Category)
            return false;

        organ = heldUid;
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

            foreach (var procedure in _proto.EnumeratePrototypes<SurgeryProcedurePrototype>().OrderBy(p => p.Priority))
            {
                if (procedure.TargetParts.Count > 0 && !procedure.TargetParts.Contains(part.ID))
                    continue;

                if (present)
                {
                    if (procedure.RequiresSevered || procedure.RequiresHeldPart)
                        continue;

                    if (procedure.RequiresBleeding
                        && (partComp == null || partComp.BleedRate <= 0f || partComp.BleedSuppressed))
                        continue;

                    if (procedure.Steps.Count > 0
                        && _proto.TryIndex(procedure.Steps[0], out var firstStep)
                        && partComp != null
                        && !StatesValid(partComp, firstStep))
                        continue;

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

                    if (procedure.RequiresHeldPart && !TryGetHeldOrgan(user, part, out _))
                        continue;
                }

                procedures.Add(procedure.ID);
            }

            if (procedures.Count == 0)
                continue;

            parts.Add(new SurgeryPartEntry(part.ID, present, !present, health, bleeding,
                _anatomy.GetDollState(body, part.ID), part.DollLayer, part.ExtraDollStates, procedures));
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
