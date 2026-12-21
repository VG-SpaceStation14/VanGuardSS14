using System.Linq;
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Contamination;

/// <summary>
/// Applies grime from the world: splashes of non-water reagents, contact with dirty objects and the
/// entity's own bleeding. All chemistry work goes through the standard
/// <see cref="SharedSolutionContainerSystem"/> so the contamination reacts like a real solution.
/// </summary>
public sealed partial class ContaminationSystem : SharedContaminationSystem
{
    /// <summary>
    /// The prototype of the solution that holds the chemistry of a stain. It carries the
    /// <c>contamination</c> id, the capacity and the reaction flag.
    /// </summary>
    public static readonly EntProtoId ContaminationSolutionPrototype = "SolutionContamination";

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
    private const float ContactTransfer = 0.1f;

    /// <summary>
    /// Stains below this level do not rub off on anything.
    /// </summary>
    private const float ContactTransferThreshold = 0.15f;

    /// <summary>
    /// How often bleeding can stain the wearer's clothing.
    /// </summary>
    private static readonly TimeSpan BleedStainInterval = TimeSpan.FromSeconds(5);

    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ReactionEntityEvent>(OnReaction);
        SubscribeLocalEvent<ItemComponent, ReactionEntityEvent>(OnItemReaction);
        SubscribeLocalEvent<ContaminationComponent, ContactInteractionEvent>(OnContact);
        SubscribeLocalEvent<ContaminationComponent, SolutionChangedEvent>(OnSolutionChanged);
        SubscribeLocalEvent<ItemComponent, MeleeHitEvent>(OnWeaponMeleeHit);
        SubscribeLocalEvent<ContaminationComponent, MeleeHitEvent>(OnBodyMeleeHit);
    }

    /// <summary>
    /// Being splashed with something that is not water stains the entity, its clothing and whatever it
    /// is holding. Items are handled by <see cref="OnItemReaction"/> because they may not have a
    /// <see cref="ContaminationComponent"/> until the splash gives them one.
    /// </summary>
    private void OnReaction(Entity<ContaminationComponent> ent, ref ReactionEntityEvent args)
    {
        // Items are handled by OnItemReaction, so an already stained item is not stained twice.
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
        if (args.Method != ReactionMethod.Touch)
            return;

        var amount = args.ReagentQuantity.Quantity.Float();

        // Water and other clean agents wash a stain instead of adding one. The cleaner is mixed
        // into the contamination solution and the standard chemistry pipeline runs over the mix,
        // so any chemical on the stain reacts with the cleaner exactly as its reaction prototype
        // describes.
        if (CleanReagents.Contains(args.Reagent.ID))
        {
            if (HasComp<ContaminationComponent>(target) && amount > 0f)
                TryWashWithReagent(
                    (target, (ContaminationComponent?) null),
                    amount * 0.04f,
                    args.Reagent.ID,
                    args.ReagentQuantity.Quantity);
            return;
        }

        var color = args.Reagent.SubstanceColor;
        if (color.A <= 0f || !CanBeContaminated(target))
            return;

        var contamination = EnsureComp<ContaminationComponent>(target);
        var stainAmount = MathF.Min(
            amount * contamination.ContaminationPerUnit,
            contamination.MaxPickupPerContact);

        var dna = GetDna(args.ReagentQuantity);
        Stain(target, stainAmount, color, args.Reagent.ID, dna, ContaminationPattern.Splash);
        StainEquipment(target, stainAmount * 0.6f, color, args.Reagent.ID, dna, ContaminationPattern.Splash);
        StainHeld(target, stainAmount * 0.5f, color, args.Reagent.ID, dna, ContaminationPattern.Splash);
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

        var transfer = ContaminationRules.GetProfile(ent.Comp.Surface).Transfer;
        var amount = MathF.Min(ContactTransfer * transfer, ent.Comp.Level * 0.2f);
        if (amount <= 0f)
            return;

        var reagent = ent.Comp.Reagents.Count > 0 ? ent.Comp.Reagents.First() : (ProtoId<ReagentPrototype>?) null;
        var dna = ent.Comp.Dna.Count > 0 ? ent.Comp.Dna.ToArray() : null;

        if (HasComp<ItemComponent>(other))
        {
            Stain(other, amount, ent.Comp.StainColor, reagent, dna, ContaminationPattern.Smear);
        }
        else if (HasComp<HandsComponent>(other))
        {
            // Gloves catch the grime; bare hands only pick up a smear of it.
            TryStainEquipment(other, amount, ent.Comp.StainColor, reagent, dna,
                slots: ["gloves"], pattern: ContaminationPattern.Smear);

            if (!_inventory.TryGetSlotEntity(other, "gloves", out _))
            {
                Stain(other, amount * 0.35f, ent.Comp.StainColor, reagent, dna, ContaminationPattern.Smear);
                TryAddHandContamination(other, amount * 0.5f, ent.Comp.StainColor, reagent, dna);
            }
        }
        else
        {
            return;
        }

        // The grime rubs off the source as it is transferred.
        TryWash((ent.Owner, (ContaminationComponent?) ent.Comp), amount);
    }

    /// <summary>
    /// Mirrors the underlying solution back into the visual state whenever the chemistry system
    /// mutates it. Reactions such as potassium + water change the reagent set, so the broadcast
    /// <see cref="Reagents"/> list has to stay in sync.
    /// </summary>
    /// <remarks>
    /// The event fires on the entity that owns the solution, and an entity can own more than one:
    /// the contamination solution as well as the bloodstream. The id of the solution tells them
    /// apart.
    /// </remarks>
    private void OnSolutionChanged(Entity<ContaminationComponent> ent, ref SolutionChangedEvent args)
    {
        // The contamination solution itself changed: mirror it into the visual state.
        if (args.Solution.Comp.Id == ContaminationComponent.SolutionId)
        {
            SyncLevelFromSolution(ent, args.Solution.Comp.Solution.Volume);
            SyncReagentsFromSolution(ent);

            if (args.Solution.Comp.Solution.Volume <= FixedPoint2.Zero)
                ent.Comp.Phase = ContaminationPhase.Clean;

            Dirty(ent.Owner, ent.Comp);
            return;
        }

        // The bloodstream changed: a bleeding wearer slowly soaks their clothing in blood. The
        // trigger is the temporary blood solution, which is where the bloodstream puts new blood.
        if (args.Solution.Comp.Id == BloodstreamComponent.DefaultBloodTemporarySolutionName)
            ApplyBleedStain(ent);
    }

    /// <summary>
    /// Bleeding slowly soaks the wearer's clothing in blood.
    /// </summary>
    /// <remarks>
    /// The trigger is the temporary blood solution changing: that is the solution the bloodstream
    /// pushes new blood into, so every time it changes the wearer has bled a little. The blood that
    /// actually ends up on the clothing comes from the main blood solution.
    /// </remarks>
    private void ApplyBleedStain(Entity<ContaminationComponent> ent)
    {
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
        var dna = GetSolutionDna(solution);

        // A slight bleed leaves a little blood; a serious one soaks through much faster.
        var amount = MathF.Min(0.03f + blood.BleedAmount * 0.015f, 0.12f);
        StainEquipment(ent.Owner, amount, color, reagent, dna, ContaminationPattern.Soak);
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
    /// gloves and clothing, and the victim's clothing. The amount scales with the force of the hit,
    /// and a single hit never covers a whole surface.
    /// </summary>
    private void ApplyMeleeStain(EntityUid weapon, EntityUid user, IReadOnlySet<EntityUid> hitEntities, DamageSpecifier damage)
    {
        if (!HasBloodyDamage(damage))
            return;

        // A typical 10-damage hit is the baseline; stronger hits splash more, weak ones less.
        var severity = Math.Clamp(damage.GetTotal().Float() / 10f, 0.5f, 2.5f);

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
                Stain(weapon, 0.35f * severity, color, reagent, dna, ContaminationPattern.Splash);
            else
                Stain(user, 0.06f * severity, color, reagent, dna, ContaminationPattern.Splash);

            // A fight covers all carried gear, including backpacks, belts and suit storage, not just
            // the outer clothing slots a frontal splash reaches.
            StainEquipment(user, 0.06f * severity, color, reagent, dna, ContaminationPattern.Splash,
                slots: SharedContaminationSystem.ImmersionSlots);
            Stain(user, 0.03f * severity, color, reagent, dna, ContaminationPattern.Splash);
            StainEquipment(hit, 0.08f * severity, color, reagent, dna, ContaminationPattern.Splash,
                slots: SharedContaminationSystem.ImmersionSlots);

            if (!_inventory.TryGetSlotEntity(user, "gloves", out _))
                TryAddHandContamination(user, 0.1f * severity, color, reagent, dna);

            break;
        }
    }

    private static bool HasBloodyDamage(DamageSpecifier damage)
    {
        return damage.DamageDict.TryGetValue("Blunt", out var blunt) && blunt.Value > 0
               || damage.DamageDict.TryGetValue("Slash", out var slash) && slash.Value > 0
               || damage.DamageDict.TryGetValue("Piercing", out var pierce) && pierce.Value > 0;
    }

    private void StainEquipment(
        EntityUid wearer,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent,
        IReadOnlyCollection<string>? dna,
        ContaminationPattern pattern,
        string[]? slots = null)
    {
        TryStainEquipment(wearer, amount, color, reagent, dna, slots, pattern);
    }

    private void StainHeld(
        EntityUid holder,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent,
        IReadOnlyCollection<string>? dna,
        ContaminationPattern pattern)
    {
        foreach (var held in _hands.EnumerateHeld(holder))
            Stain(held, amount, color, reagent, dna, pattern);
    }

    /// <summary>
    /// Stains an entity, adding the contamination component to items that do not have it yet.
    /// </summary>
    private void Stain(
        EntityUid target,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent,
        IReadOnlyCollection<string>? dna,
        ContaminationPattern pattern)
    {
        if (amount <= 0f || !CanBeContaminated(target))
            return;

        var contamination = EnsureComp<ContaminationComponent>(target);
        TryExposeContamination((target, contamination), amount, color, reagent, dna, pattern);
    }

    /// <summary>
    /// Routes a reagent addition through the standard chemistry system. The contamination solution
    /// is created on demand on the entity (no separate child entity, no
    /// <see cref="SolutionManagerComponent"/> overhead), so adding it triggers
    /// <see cref="SharedSolutionContainerSystem.UpdateChemicals"/> and the standard reaction
    /// pipeline runs automatically.
    /// </summary>
    protected override void AddReagentToSolution(
        EntityUid uid,
        ProtoId<ReagentPrototype> reagent,
        float amount,
        IReadOnlyCollection<string>? dna = null)
    {
        // Translate the visual contamination amount into the actual reagent units that go into the
        // underlying solution. The ratio is set so a freshly stained item can show the chemistry
        // pipeline in action without flooding the solution beyond <see cref="ContaminationComponent.MaxLevel"/>.
        var reagentAmount = FixedPoint2.New(amount * ContaminationComponent.VolumeToLevel);
        if (reagentAmount <= FixedPoint2.Zero)
            return;

        var solution = EnsureContaminationSolution(uid);
        if (solution == null)
            return;

        // Remember the child solution entity so other systems (and our own event handlers) can
        // reach the chemistry bookkeeping without re-resolving it.
        if (TryComp<ContaminationComponent>(uid, out var contamination))
            contamination.Solution = solution;

        var add = new Solution();
        if (dna is { Count: > 0 })
        {
            // Only the first DNA strand is encoded so a stain from a single source keeps its
            // evidence. Multiple strands on the same reagent would collide, and the visual stain
            // already aggregates DNA in <see cref="ContaminationComponent.Dna"/>.
            var strand = dna.First();
            add.AddReagent(
                new ReagentId(reagent, new List<ReagentData> { new DnaData { DNA = strand } }),
                reagentAmount);
        }
        else
        {
            add.AddReagent(reagent, reagentAmount);
        }

        _solutions.AddSolution(solution.Value, add);
    }

    /// <summary>
    /// Creates the contamination solution on the entity if it does not already have one. Returns
    /// null when the entity is no longer alive.
    /// </summary>
    /// <remarks>
    /// The solution lives on a child entity inside the entity's solution container, the same way
    /// the bloodstream, a towel's soak or a backpack's contents do. It is spawned from the
    /// <c>SolutionContamination</c> prototype, which already carries the <c>contamination</c> id, the
    /// capacity and the reaction flag, so nothing about it has to be patched up at runtime.
    /// </remarks>
    private Entity<SolutionComponent>? EnsureContaminationSolution(EntityUid uid)
    {
        if (!Exists(uid) || TerminatingOrDeleted(uid))
            return null;

        // Already there? Then nothing to do.
        Entity<SolutionComponent>? solution = null;
        if (TryComp<SolutionManagerComponent>(uid, out var manager)
            && _solutions.TryGetSolution((uid, manager), ContaminationComponent.SolutionId, out var existing, out _))
        {
            solution = existing;
        }
        else
        {
            EnsureComp<SolutionManagerComponent>(uid);

            var container = _container.EnsureContainer<Container>(
                uid,
                SolutionManagerComponent.DefaultContainerId,
                out _);

            // Spawning from the prototype gives the solution its id, capacity and reaction flag
            // without touching them afterwards.
            solution = _solutions.CreateSolution(ContaminationSolutionPrototype, container);
        }

        return solution;
    }

    /// <summary>
    /// Mirrors the reagent list and DNA from the underlying solution back onto the component. The
    /// reaction pipeline can swap reagents in and out (for example potassium becomes potassium
    /// hydroxide and hydrogen), so the broadcast reagent list has to be rebuilt from the actual
    /// solution contents rather than from the add-side bookkeeping.
    /// </summary>
    private void SyncReagentsFromSolution(Entity<ContaminationComponent> ent)
    {
        Solution? solution = null;
        if (ent.Comp.Solution is { } child)
        {
            solution = child.Comp.Solution;
        }
        else if (TryComp<SolutionComponent>(ent.Owner, out var direct)
                 && direct.Id == ContaminationComponent.SolutionId)
        {
            solution = direct.Solution;
        }

        if (solution == null)
        {
            ent.Comp.Reagents.Clear();
            return;
        }

        var previousDna = new HashSet<string>(ent.Comp.Dna);
        ent.Comp.Reagents.Clear();
        ent.Comp.Dna.Clear();

        foreach (var quantity in solution.Contents)
        {
            ent.Comp.Reagents.Add(quantity.Reagent.Prototype);

            if (quantity.Reagent.Data is not { } data)
                continue;

            foreach (var reagentData in data)
            {
                if (reagentData is not DnaData dnaData || string.IsNullOrEmpty(dnaData.DNA))
                    continue;

                ent.Comp.Dna.Add(dnaData.DNA);
            }
        }

        // DNA may have been washed off, in which case the forensic mirror needs to forget it.
        if (previousDna.Count != ent.Comp.Dna.Count || !previousDna.SetEquals(ent.Comp.Dna))
        {
            if (TryComp<ForensicsComponent>(ent.Owner, out var forensics))
            {
                var changed = false;
                foreach (var strand in previousDna)
                {
                    if (!ent.Comp.Dna.Contains(strand) && forensics.DNAs.Remove(strand))
                        changed = true;
                }
                if (changed)
                    Dirty(ent.Owner, forensics);
            }
        }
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
