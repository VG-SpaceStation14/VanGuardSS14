using System.Linq;
using Content.Server._VanGuard.Fluids;
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Chemistry.Components;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Contamination;

/// <summary>
/// Applies grime from the world: splashes of non-water reagents, contact with dirty objects and the
/// entity's own bleeding.
/// </summary>
/// <remarks>
/// The handler is anchored on <see cref="ContaminationComponent"/> rather than on
/// <see cref="ReactiveComponent"/>: the reactive event already has an owner in the shared effects
/// system, and an entity may only have a single subscription per component and event.
/// </remarks>
public sealed partial class ContaminationSystem : SharedContaminationSystem
{
    /// <summary>
    /// Reagents that clean instead of staining. Everything else leaves a stain.
    /// </summary>
    private static readonly HashSet<string> CleanReagents =
    [
        "Water",
        "Holywater",
        "Bleach",
        "SpaceCleaner",
        "SoapReagent",
    ];

    /// <summary>
    /// How much grime is rubbed off on whatever a dirty entity touches.
    /// </summary>
    private const float ContactTransfer = 0.12f;

    /// <summary>
    /// Stains below this level do not rub off on anything.
    /// </summary>
    private const float ContactTransferThreshold = 0.25f;

    /// <summary>
    /// How often bleeding can stain the wearer's clothing.
    /// </summary>
    private static readonly TimeSpan BleedStainInterval = TimeSpan.FromSeconds(5);

    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private readonly HashSet<Entity<ItemComponent>> _puddleItems = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ReactionEntityEvent>(OnReaction);
        SubscribeLocalEvent<ItemComponent, ReactionEntityEvent>(OnItemReaction);
        SubscribeLocalEvent<ContaminationComponent, ContactInteractionEvent>(OnContact);
        SubscribeLocalEvent<ContaminationComponent, SolutionChangedEvent>(OnBloodChanged);
        SubscribeLocalEvent<PuddleFootprintComponent, SolutionChangedEvent>(OnPuddleChanged);
        SubscribeLocalEvent<ItemComponent, MeleeHitEvent>(OnWeaponMeleeHit);
        SubscribeLocalEvent<ContaminationComponent, MeleeHitEvent>(OnBodyMeleeHit);
    }

    /// <summary>
    /// Being splashed with something that is not water stains the entity, its clothing and whatever it
    /// is holding.
    /// </summary>
    private void OnReaction(Entity<ContaminationComponent> ent, ref ReactionEntityEvent args)
    {
        // Items are handled through ItemComponent below, so an already stained item is not stained twice.
        if (HasComp<ItemComponent>(ent.Owner))
            return;

        ApplySplash(ent.Owner, ref args);
    }

    /// <summary>
    /// Splashes stain items as well. Items only get the contamination component once they are dirty,
    /// so the handler is anchored on the component every item has.
    /// </summary>
    private void OnItemReaction(Entity<ItemComponent> ent, ref ReactionEntityEvent args)
    {
        ApplySplash(ent.Owner, ref args);
    }

    private void ApplySplash(EntityUid target, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch || CleanReagents.Contains(args.Reagent.ID))
            return;

        var color = args.Reagent.SubstanceColor;
        if (color.A <= 0f)
            return;

        var contamination = EnsureComp<ContaminationComponent>(target);
        var amount = MathF.Min(
            args.ReagentQuantity.Quantity.Float() * contamination.ContaminationPerUnit,
            contamination.MaxPickupPerContact);

        var dna = GetDna(args.ReagentQuantity);
        Stain(target, amount, color, args.Reagent.ID, dna);
        StainEquipment(target, amount * 0.7f, color, args.Reagent.ID, dna);
        StainHeld(target, amount * 0.7f, color, args.Reagent.ID, dna);
    }

    /// <summary>
    /// Touching a dirty object rubs a little of the grime off onto gloves or bare hands, and dirty
    /// hands leave a smear on the object they touch. The source loses what it transferred, so
    /// picking the same item up and dropping it again wears the stain off instead of coating the
    /// carrier completely.
    /// </summary>
    private void OnContact(Entity<ContaminationComponent> ent, ref ContactInteractionEvent args)
    {
        if (ent.Comp.Level < ContactTransferThreshold)
            return;

        var other = args.Other;
        if (other == ent.Owner || other == EntityUid.Invalid)
            return;

        var amount = MathF.Min(ContactTransfer, ent.Comp.Level * 0.2f);
        if (amount <= 0f)
            return;

        var reagent = ent.Comp.Reagents.Count > 0 ? ent.Comp.Reagents.First() : (ProtoId<ReagentPrototype>?) null;
        var dna = ent.Comp.Dna.Count > 0 ? ent.Comp.Dna.ToArray() : null;

        if (HasComp<ItemComponent>(other))
        {
            Stain(other, amount, ent.Comp.StainColor, reagent, dna);
        }
        else if (HasComp<HandsComponent>(other))
        {
            // Gloves catch the grime; bare hands only pick up a smear of it.
            TryStainEquipment(other, amount, ent.Comp.StainColor, reagent, dna, slots: ["gloves"]);

            if (!_inventory.TryGetSlotEntity(other, "gloves", out _))
                Stain(other, amount * 0.4f, ent.Comp.StainColor, reagent, dna);
        }
        else
        {
            return;
        }

        // The grime rubs off the source as it is transferred.
        TryWash((ent.Owner, (ContaminationComponent?) ent.Comp), amount);
    }

    /// <summary>
    /// Bleeding slowly soaks the wearer's clothing in blood.
    /// </summary>
    private void OnBloodChanged(Entity<ContaminationComponent> ent, ref SolutionChangedEvent args)
    {
        if (args.Solution.Comp.Id != BloodstreamComponent.DefaultBloodTemporarySolutionName)
            return;

        if (!TryComp<BloodstreamComponent>(ent.Owner, out var blood) || blood.BleedAmount <= 0f)
            return;

        var now = _timing.CurTime;
        if (now < ent.Comp.NextBleedStain)
            return;

        ent.Comp.NextBleedStain = now + BleedStainInterval;

        if (!_solutions.ResolveSolution(ent.Owner, blood.BloodSolutionName, ref blood.BloodSolution, out var solution))
            return;

        if (solution.Contents.Count == 0)
            return;

        var color = solution.GetColor(ProtoMan);
        var reagent = solution.Contents[0].Reagent.Prototype;

        StainEquipment(ent.Owner, 0.12f, color, reagent, null);
    }

    /// <summary>
    /// Hitting someone with a weapon bloodies the weapon.
    /// </summary>
    private void OnWeaponMeleeHit(Entity<ItemComponent> weapon, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        ApplyMeleeStain(weapon.Owner, args.User, args.HitEntities, args.BaseDamage);
    }

    /// <summary>
    /// Unarmed attacks are raised on the attacker itself, which bloodies the hands and clothing.
    /// Weapons are handled above, so an already bloody weapon is not stained twice.
    /// </summary>
    private void OnBodyMeleeHit(Entity<ContaminationComponent> attacker, ref MeleeHitEvent args)
    {
        if (!args.IsHit || HasComp<ItemComponent>(attacker.Owner))
            return;

        ApplyMeleeStain(attacker.Owner, attacker.Owner, args.HitEntities, args.BaseDamage);
    }

    /// <summary>
    /// Violence leaves blood on everything involved, like in the reference: the weapon, the attacker's
    /// gloves and clothing, and the victim's clothing.
    /// </summary>
    private void ApplyMeleeStain(EntityUid weapon, EntityUid user, IReadOnlySet<EntityUid> hitEntities, DamageSpecifier damage)
    {
        if (!HasBloodyDamage(damage))
            return;

        foreach (var hit in hitEntities)
        {
            if (!TryComp<BloodstreamComponent>(hit, out var blood))
                continue;

            if (!_solutions.ResolveSolution(hit, blood.BloodSolutionName, ref blood.BloodSolution, out var solution))
                continue;

            if (solution.Contents.Count == 0)
                continue;

            var color = solution.GetColor(ProtoMan);
            var reagent = solution.Contents[0].Reagent.Prototype;
            var dna = GetSolutionDna(solution);

            if (weapon != user)
                Stain(weapon, 0.35f, color, reagent, dna);
            else
                Stain(user, 0.15f, color, reagent, dna);

            StainEquipment(user, 0.12f, color, reagent, dna);
            Stain(user, 0.08f, color, reagent, dna);
            StainEquipment(hit, 0.15f, color, reagent, dna);

            break;
        }
    }

    private static bool HasBloodyDamage(DamageSpecifier damage)
    {
        return damage.DamageDict.TryGetValue("Blunt", out var blunt) && blunt.Value > 0
               || damage.DamageDict.TryGetValue("Slash", out var slash) && slash.Value > 0
               || damage.DamageDict.TryGetValue("Piercing", out var pierce) && pierce.Value > 0;
    }

    /// <summary>
    /// Items lying in a puddle of something that is not water slowly soak it up.
    /// </summary>
    private void OnPuddleChanged(Entity<PuddleFootprintComponent> puddle, ref SolutionChangedEvent args)
    {
        if (!TryComp<PuddleComponent>(puddle.Owner, out var puddleComp))
            return;

        if (!_solutions.ResolveSolution(puddle.Owner, puddleComp.SolutionName, ref puddleComp.Solution, out var solution))
            return;

        var total = solution.Volume.Float();
        if (total <= 0f)
            return;

        var water = solution.GetTotalPrototypeQuantity(PuddleContactSystem.WaterReagents).Float();
        if (water / total >= PuddleContactSystem.WaterShareThreshold)
            return;

        var color = solution.GetColor(ProtoMan);
        if (color.A <= 0f)
            return;

        var reagent = solution.Contents
            .OrderByDescending(quantity => quantity.Quantity)
            .First()
            .Reagent
            .Prototype;
        var dna = GetSolutionDna(solution);

        _puddleItems.Clear();
        _lookup.GetEntitiesInRange(Transform(puddle.Owner).Coordinates, 0.4f, _puddleItems);

        foreach (var item in _puddleItems)
            Stain(item.Owner, 0.04f, color, reagent, dna);
    }

    private static List<string>? GetSolutionDna(Solution solution)
    {
        List<string>? dna = null;
        foreach (var reagent in solution.Contents)
        {
            if (reagent.Reagent.Data is not { } data)
                continue;

            foreach (var reagentData in data)
            {
                if (reagentData is not DnaData dnaData || string.IsNullOrEmpty(dnaData.DNA))
                    continue;

                dna ??= [];
                if (!dna.Contains(dnaData.DNA))
                    dna.Add(dnaData.DNA);
            }
        }

        return dna;
    }

    private void StainEquipment(EntityUid wearer, float amount, Color color, ProtoId<ReagentPrototype>? reagent, IReadOnlyCollection<string>? dna)
    {
        TryStainEquipment(wearer, amount, color, reagent, dna);
    }

    private void StainHeld(EntityUid holder, float amount, Color color, ProtoId<ReagentPrototype>? reagent, IReadOnlyCollection<string>? dna)
    {
        foreach (var held in _hands.EnumerateHeld(holder))
            Stain(held, amount, color, reagent, dna);
    }

    /// <summary>
    /// Stains an entity, adding the contamination component to items that do not have it yet.
    /// </summary>
    private void Stain(EntityUid target, float amount, Color color, ProtoId<ReagentPrototype>? reagent, IReadOnlyCollection<string>? dna)
    {
        if (amount <= 0f)
            return;

        var contamination = EnsureComp<ContaminationComponent>(target);
        TryAddContamination((target, contamination), amount, color, reagent, dna);
    }

    private static List<string>? GetDna(ReagentQuantity quantity)
    {
        if (quantity.Reagent.Data is not { } data)
            return null;

        List<string>? dna = null;
        foreach (var reagentData in data)
        {
            if (reagentData is not DnaData dnaData || string.IsNullOrEmpty(dnaData.DNA))
                continue;

            dna ??= [];
            dna.Add(dnaData.DNA);
        }

        return dna;
    }
}
