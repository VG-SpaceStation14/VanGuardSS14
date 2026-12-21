using System.Linq;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.NodeContainer;
using Content.Shared.SubFloor;
using Robust.Shared.Containers;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Contamination;

/// <summary>
/// Shared API for the contamination state. The reagent handling lives on the underlying
/// <see cref="SolutionComponent"/>; this system owns the visual side and routes incoming
/// contamination into the proper solution so the standard SS14 chemistry system can react.
/// </summary>
public abstract partial class SharedContaminationSystem : EntitySystem
{
    /// <summary>
    /// Slots that are exposed to a splash or a direct contact on the wearer.
    /// </summary>
    public static readonly string[] SplashSlots =
    [
        "outerClothing",
        "jumpsuit",
        "gloves",
        "shoes",
        "mask",
        "head",
        "eyes",
    ];

    /// <summary>
    /// All externally worn gear, including things on the back and waist. Used when the wearer is
    /// immersed in a dirty liquid (falling over, crawling) rather than just splashed from the front.
    /// </summary>
    public static readonly string[] ImmersionSlots =
    [
        "outerClothing",
        "jumpsuit",
        "gloves",
        "shoes",
        "mask",
        "head",
        "eyes",
        "back",
        "belt",
        "suitstorage",
        "neck",
        "ears",
        "id",
    ];

    /// <summary>
    /// Slots that get stained together with their wearer.
    /// </summary>
    public static readonly string[] StainableSlots = SplashSlots;

    /// <summary>
    /// Slot flags of the slots stains can land on.
    /// </summary>
    private static readonly Dictionary<string, SlotFlags> SlotFlagsBySlot = new()
    {
        ["outerClothing"] = SlotFlags.OUTERCLOTHING,
        ["jumpsuit"] = SlotFlags.INNERCLOTHING,
        ["gloves"] = SlotFlags.GLOVES,
        ["shoes"] = SlotFlags.FEET,
        ["mask"] = SlotFlags.MASK,
        ["head"] = SlotFlags.HEAD,
        ["eyes"] = SlotFlags.EYES,
    };

    /// <summary>
    /// Relative surface area of each worn slot. A glove or a pair of glasses should not soak up the
    /// same amount of blood as a whole jumpsuit.
    /// </summary>
    private static readonly Dictionary<string, float> SlotAreaFactor = new()
    {
        ["outerClothing"] = 1.00f,
        ["jumpsuit"] = 0.85f,
        ["gloves"] = 0.45f,
        ["shoes"] = 0.55f,
        ["mask"] = 0.30f,
        ["head"] = 0.40f,
        ["eyes"] = 0.20f,
        ["back"] = 0.70f,
        ["belt"] = 0.35f,
        ["suitstorage"] = 0.45f,
        ["neck"] = 0.25f,
        ["ears"] = 0.25f,
        ["id"] = 0.15f,
    };

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>
    /// Volume (in contamination units) that maps to a fully covered surface. The underlying
    /// solution uses the same scale, so <see cref="ContaminationComponent.Level"/> can be derived
    /// directly from <c>solution.Volume / VolumeToLevel</c>.
    /// </summary>
    public const float VolumeToLevel = ContaminationComponent.VolumeToLevel;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>
    /// Whether an entity is something contamination can visibly settle on: a body or a loose item.
    /// </summary>
    /// <remarks>
    /// Pipes, vents, scrubbers and other station fixtures often carry an <see cref="ItemComponent"/>
    /// (so they can be wrenched up and carried), but they are anchored while installed and must not
    /// accumulate grime or blood like a dropped tool does.
    /// </remarks>
    public bool CanBeContaminated(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || Transform(uid).Anchored)
            return false;

        // Pipes, vents, scrubbers and other installed atmos/disposal fixtures are carryable items
        // too, so they have to be excluded explicitly rather than by ItemComponent alone.
        if (HasComp<AtmosPipeLayersComponent>(uid)
            || HasComp<AtmosDeviceComponent>(uid)
            || HasComp<SubFloorHideComponent>(uid)
            || HasComp<NodeContainerComponent>(uid))
            return false;

        // A loose item lying in the world is dynamic. Station fixtures that carry ItemComponent are
        // static even before anchor state is applied, so they stay clean as well. Items in a hand,
        // pocket or inventory container are exempt from the static check.
        if (!_container.TryGetContainingContainer(uid, out _)
            && TryComp<PhysicsComponent>(uid, out var physics)
            && physics.BodyType == BodyType.Static)
            return false;

        return HasComp<ItemComponent>(uid) || HasComp<ContaminationComponent>(uid);
    }

    /// <summary>
    /// Stains weaker than this are not worth mentioning when examining.
    /// </summary>
    private const float MinExamineLevel = 0.05f;

    private void OnExamined(Entity<ContaminationComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (ent.Comp.Level >= MinExamineLevel)
        {
            var phase = ent.Comp.Phase;
            var key = phase switch
            {
                ContaminationPhase.Spotted => ent.Comp.Reagents.Count == 0
                    ? "contamination-examine-light"
                    : "contamination-examine-light-stained",
                ContaminationPhase.Heavy or ContaminationPhase.Covered => ent.Comp.Reagents.Count == 0
                    ? "contamination-examine-heavy"
                    : "contamination-examine-heavy-stained",
                _ => ent.Comp.Reagents.Count == 0
                    ? "contamination-examine"
                    : "contamination-examine-stained",
            };

            if (ent.Comp.Reagents.Count == 0)
            {
                args.PushMarkup(Loc.GetString(key, ("entity", ent.Owner)));
            }
            else
            {
                args.PushMarkup(Loc.GetString(key,
                    ("entity", ent.Owner),
                    ("reagents", DescribeReagents(ent.Comp))));
            }
        }

        // For a person, name the dirty clothes as well, so it is clear what exactly is stained and
        // with what it looks like it is stained.
        if (!HasComp<InventoryComponent>(ent.Owner))
            return;

        if (ent.Comp.HandLevel >= MinExamineLevel)
        {
            var hands = ent.Comp.HandReagents.Count == 0
                ? Loc.GetString("contamination-examine-hands", ("entity", ent.Owner))
                : Loc.GetString("contamination-examine-hands-stained",
                    ("entity", ent.Owner),
                    ("reagents", string.Join(", ", ent.Comp.HandReagents.Select(reagent => ProtoMan.Index(reagent).LocalizedName))));

            args.PushMarkup(hands);
        }

        foreach (var slot in ImmersionSlots)
        {
            if (!_inventory.TryGetSlotEntity(ent.Owner, slot, out var item))
                continue;

            if (!TryComp<ContaminationComponent>(item, out var worn) || worn.Level < MinExamineLevel)
                continue;

            args.PushMarkup(Loc.GetString("contamination-examine-worn",
                ("item", MetaData(item.Value).EntityName),
                ("reagents", DescribeReagents(worn))));
        }
    }

    private string DescribeReagents(ContaminationComponent contamination)
    {
        if (contamination.Reagents.Count == 0)
            return Loc.GetString("contamination-examine-grime");

        return string.Join(", ", contamination.Reagents.Select(reagent => ProtoMan.Index(reagent).LocalizedName));
    }

    /// <summary>
    /// Adds a stain of the given colour to an entity, optionally backed by a real reagent and its
    /// DNA. The amount is stored both in the visual <see cref="ContaminationComponent.Level"/> and
    /// in the underlying <see cref="Solution"/>, so the chemistry system can react.
    /// </summary>
    /// <remarks>
    /// When no reagent is provided the contamination is purely cosmetic; the underlying solution
    /// still exists but holds no chemistry. The visual phase is derived from
    /// <see cref="ContaminationComponent.Level"/>.
    /// </remarks>
    public bool TryAddContamination(
        Entity<ContaminationComponent?> ent,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent = null,
        IReadOnlyCollection<string>? dna = null,
        ContaminationPattern? pattern = null)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f || !CanBeContaminated(ent.Owner))
            return false;

        var comp = ent.Comp;
        EnsureMetadata(ent.Owner, comp);

        var oldLevel = comp.Level;
        var total = oldLevel + amount;

        if (total <= 0f)
            return false;

        // The visual pattern follows whichever source currently dominates the stain, so a single
        // small splash does not overwrite the look of a soaked garment.
        if (pattern is { } requested && (oldLevel <= 0f || amount >= oldLevel * 0.5f))
            comp.Pattern = requested;

        comp.StainColor = oldLevel <= 0f
            ? color
            : Color.InterpolateBetween(comp.StainColor, color, amount / total);

        // The visual level is capped at <see cref="ContaminationComponent.MaxLevel"/>. The clamp
        // only applies to the visual value; the amount written to the underlying solution follows
        // the real delta, so the solution volume stays in lockstep with the level.
        comp.Level = Math.Clamp(total, 0f, ContaminationComponent.MaxLevel);
        comp.Phase = ContaminationRules.GetPhase(comp.Level);

        // The amount actually written to the underlying solution is the capped delta, so the
        // solution volume stays in lockstep with the visual level even when the surface is
        // already nearly saturated and the diminishing return caps the addition.
        var reagentAmount = Math.Min(amount, comp.Level - oldLevel);

        if (reagent != null)
        {
            comp.Reagents.Add(reagent.Value);
            AddReagentToSolution(ent.Owner, reagent.Value, reagentAmount, dna);
        }

        if (dna != null)
        {
            foreach (var strand in dna)
            {
                // The DNA may already be mirrored onto the component from the underlying solution
                // (the chemistry pipeline carries the strand as reagent data), so the set add can
                // report "already present". The forensic record still has to be written in that
                // case — the mirror only keeps the component in sync, it does not touch the
                // forensic ledger.
                comp.Dna.Add(strand);
                AddForensicDna(ent.Owner, strand);
            }
        }

        Dirty(ent.Owner, comp);
        return true;
    }

    /// <summary>
    /// Applies contamination from a real exposure, taking the surface material, the size of the
    /// item, the contaminant and the already present grime into account.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="TryAddContamination"/>, which is the low-level "add exactly this much"
    /// operation, this method is what world interactions use: cloth absorbs more than metal, a
    /// large item looks less covered by the same amount of liquid, thick or blood-like reagents
    /// stick harder, and a nearly full surface picks up progressively less.
    /// </remarks>
    public bool TryExposeContamination(
        Entity<ContaminationComponent?> ent,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent = null,
        IReadOnlyCollection<string>? dna = null,
        ContaminationPattern pattern = ContaminationPattern.Soak)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f || !CanBeContaminated(ent.Owner))
            return false;

        var comp = ent.Comp;
        EnsureMetadata(ent.Owner, comp);

        var profile = ContaminationRules.GetProfile(comp.Surface);
        var remaining = Math.Clamp(1f - comp.Level, 0f, 1f);
        var diminishing = MathF.Pow(remaining, ContaminationRules.DiminishingExponent);
        var effective = amount * profile.Absorption * GetReagentPotency(reagent) * diminishing;

        if (TryComp<ItemComponent>(ent.Owner, out var item)
            && ProtoMan.TryIndex(item.Size, out var size))
        {
            effective *= ContaminationRules.GetItemSizeFactor(size.Weight);
        }

        if (effective <= 0.0001f)
            return false;

        return TryAddContamination((ent.Owner, comp), effective, color, reagent, dna, pattern);
    }

    /// <summary>
    /// Stains the clothing a wearer has in <see cref="StainableSlots"/>, or just the given slots.
    /// </summary>
    public void TryStainEquipment(
        EntityUid wearer,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent = null,
        IReadOnlyCollection<string>? dna = null,
        string[]? slots = null,
        ContaminationPattern pattern = ContaminationPattern.Splash)
    {
        if (amount <= 0f)
            return;

        var covered = GetCoveredFlags(wearer);

        foreach (var slot in slots ?? StainableSlots)
        {
            if (!_inventory.TryGetSlotEntity(wearer, slot, out var item))
                continue;

            var factor = GetCoverageFactor(slot, covered) * GetSlotAreaFactor(slot);
            if (factor <= 0f)
                continue;

            var contamination = EnsureComp<ContaminationComponent>(item.Value);
            TryExposeContamination((item.Value, contamination), amount * factor, color, reagent, dna, pattern);
        }
    }

    /// <summary>
    /// Adds blood to a pair of bare hands, blending the colour and remembering the DNA.
    /// </summary>
    public bool TryAddHandContamination(
        EntityUid uid,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent = null,
        IReadOnlyCollection<string>? dna = null)
    {
        if (!TryComp<ContaminationComponent>(uid, out var comp) || amount <= 0f)
            return false;

        var total = comp.HandLevel + amount;
        comp.HandColor = comp.HandLevel <= 0f
            ? color
            : Color.InterpolateBetween(comp.HandColor, color, amount / total);
        comp.HandLevel = Math.Clamp(total, 0f, ContaminationComponent.MaxLevel);

        if (reagent != null)
            comp.HandReagents.Add(reagent.Value);

        if (dna != null)
            comp.HandDna.UnionWith(dna);

        return true;
    }

    /// <summary>
    /// Washes blood off a pair of hands. When the blood is gone, its evidence goes with it.
    /// </summary>
    public bool TryWashHands(EntityUid uid, float amount)
    {
        if (!TryComp<ContaminationComponent>(uid, out var comp) || amount <= 0f || comp.HandLevel <= 0f)
            return false;

        comp.HandLevel = MathF.Max(0f, comp.HandLevel - amount);

        if (comp.HandLevel <= 0f)
        {
            comp.HandColor = Color.White;
            comp.HandDna.Clear();
            comp.HandReagents.Clear();
        }

        return true;
    }

    /// <summary>
    /// Collects the DNA carried by a solution, so hands and tracks can store it as evidence.
    /// </summary>
    public static List<string>? GetSolutionDna(Solution solution)
    {
        List<string>? dna = null;

        foreach (var quantity in solution.Contents)
        {
            if (quantity.Reagent.Data is not { } data)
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

    /// <summary>
    /// How strongly a reagent sticks to a surface. Thick stains are harder to scuff off; blood is
    /// the classic example of a stain that stays visible and carries evidence.
    /// </summary>
    public float GetReagentPotency(ProtoId<ReagentPrototype>? reagent)
    {
        if (reagent is not { } id || !ProtoMan.TryIndex(id, out var prototype))
            return 1f;

        var potency = 0.85f + Math.Clamp(prototype.Viscosity, 0f, 0.5f) * 0.5f;

        if (IsBloodReagent(id, prototype, 0))
            potency = MathF.Max(potency, 1.15f);

        return potency;
    }

    private bool IsBloodReagent(ProtoId<ReagentPrototype> id, ReagentPrototype prototype, int depth)
    {
        if (id == "Blood")
            return true;

        if (depth >= 8 || prototype.Parents == null)
            return false;

        foreach (var parent in prototype.Parents)
        {
            if (!ProtoMan.TryIndex<ReagentPrototype>(parent, out var parentPrototype))
                continue;

            if (IsBloodReagent(parent, parentPrototype, depth + 1))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Resolves the material of an entity from its existing components. Humanoids are skin, cloth
    /// clothing is soft, and metal or glass items come from their physical composition when present.
    /// </summary>
    public ContaminationSurfaceKind ResolveSurfaceKind(EntityUid uid)
    {
        if (HasComp<BloodstreamComponent>(uid))
            return ContaminationSurfaceKind.Skin;

        if (TryComp<PhysicalCompositionComponent>(uid, out var composition)
            && composition.MaterialComposition.Count > 0)
        {
            var best = ContaminationSurfaceKind.Unknown;
            var bestAmount = 0;

            foreach (var (material, amount) in composition.MaterialComposition)
            {
                var kind = ClassifyMaterial(material.Id);
                if (kind == ContaminationSurfaceKind.Unknown || amount <= bestAmount)
                    continue;

                best = kind;
                bestAmount = amount;
            }

            if (best != ContaminationSurfaceKind.Unknown)
                return best;
        }

        if (HasComp<ClothingComponent>(uid))
            return ContaminationSurfaceKind.Soft;

        if (HasComp<ItemComponent>(uid))
            return ContaminationSurfaceKind.Hard;

        return ContaminationSurfaceKind.Hard;
    }

    private static ContaminationSurfaceKind ClassifyMaterial(string id)
    {
        if (id.Contains("Glass"))
            return ContaminationSurfaceKind.Glass;

        return id switch
        {
            "Cloth" or "Cotton" or "Durathread" or "Cardboard" or "Paper" or "WebSilk"
                or "Biomass" or "Meat" or "Bones" or "Leather" => ContaminationSurfaceKind.Soft,
            "Wood" => ContaminationSurfaceKind.Wood,
            "Steel" or "Gold" or "Silver" or "Brass" or "Plasteel" or "Uranium" or "Bananium"
                or "Diamond" or "Plastic" or "Plasma" or "RawIron" or "RawGold"
                or "RawSilver" or "RawDiamond" or "RawPlasma" or "RawUranium" or "RawBananium" =>
                ContaminationSurfaceKind.Hard,
            _ => ContaminationSurfaceKind.Unknown,
        };
    }

    private void EnsureMetadata(EntityUid uid, ContaminationComponent comp)
    {
        if (comp.Surface == ContaminationSurfaceKind.Unknown)
            comp.Surface = ResolveSurfaceKind(uid);

        if (comp.PatternSeed < 0)
            comp.PatternSeed = ComputePatternSeed(uid, comp.Pattern);
    }

    private static int ComputePatternSeed(EntityUid uid, ContaminationPattern pattern)
    {
        unchecked
        {
            var hash = (uint)uid.Id * 0x9E3779B1u;
            hash ^= (uint)pattern * 0x85EBCA6Bu;
            hash ^= hash >> 16;
            hash *= 0x7FEB352Du;
            hash ^= hash >> 15;
            hash *= 0x846CA68Bu;
            hash ^= hash >> 16;
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    private static float GetSlotAreaFactor(string slot)
    {
        return SlotAreaFactor.GetValueOrDefault(slot, 1f);
    }

    /// <summary>
    /// Slot flags that are currently hidden by a higher clothing layer. The reference slot-block
    /// mechanism already records which slots an outer garment covers, so reuse it instead of
    /// duplicating clothing rules.
    /// </summary>
    private SlotFlags GetCoveredFlags(EntityUid wearer)
    {
        if (!TryComp<InventoryComponent>(wearer, out var inventory))
            return SlotFlags.NONE;

        var covered = SlotFlags.NONE;

        foreach (var slot in inventory.Slots)
        {
            if (!_inventory.TryGetSlotEntity(wearer, slot.Name, out var item))
                continue;

            if (TryComp<SlotBlockComponent>(item, out var block))
                covered |= block.Slots;
        }

        return covered;
    }

    /// <summary>
    /// How much of a stain reaches a slot that is hidden by another garment. A full suit hides the
    /// clothing underneath completely, a jacket only covers part of it and lets some blood through.
    /// </summary>
    private static float GetCoverageFactor(string slot, SlotFlags covered)
    {
        if (!SlotFlagsBySlot.TryGetValue(slot, out var flags) || (covered & flags) == 0)
            return 1f;

        // A sealed helmet hides the face completely.
        if ((flags & (SlotFlags.MASK | SlotFlags.EYES)) != 0)
            return 0f;

        // A suit that also covers hands or feet is a full-body suit and nothing reaches the layers
        // underneath it. A jacket that only covers the torso lets a little blood through.
        return (covered & (SlotFlags.GLOVES | SlotFlags.FEET)) != 0 ? 0f : 0.25f;
    }

    /// <summary>
    /// Removes contamination from an entity without introducing any reagent.
    /// <paramref name="amount"/> is in contamination units.
    /// </summary>
    /// <remarks>
    /// This is the "dirt rubs off / gets worn away" operation. It deliberately does <b>not</b> add a
    /// reagent, because a caller that has no cleaning liquid at hand must not conjure one: doing
    /// so would let the chemistry pipeline fire reactions that the reaction prototypes never
    /// authorised. Footsteps wearing a stain down and grime transferring between surfaces both go
    /// through here.
    ///
    /// To actually clean something, use <see cref="TryWashWithReagent"/>, which mixes in the
    /// cleaning reagent that is really present and lets the standard chemistry run on it.
    /// </remarks>
    public bool TryWash(Entity<ContaminationComponent?> ent, float amount)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f || ent.Comp.Level <= 0f)
            return false;

        var comp = ent.Comp;
        EnsureMetadata(ent.Owner, comp);

        var washSpeed = ContaminationRules.GetProfile(comp.Surface).WashSpeed;
        var newLevel = Math.Max(0f, comp.Level - amount * washSpeed);

        // Flush a proportional amount of the underlying solution. No reagent is added, so no
        // reaction can be triggered here — the reagents simply leave with the dirt.
        if (_solutions.ResolveSolution(ent.Owner, ContaminationComponent.SolutionId, ref ent.Comp.Solution, out var existingSol)
            && existingSol != null
            && existingSol.Volume > FixedPoint2.Zero)
        {
            // The amount that leaves is scaled by the surface's wash speed, so a soft surface
            // keeps its stain longer than a hard one, exactly as the level field says.
            var dirt = FixedPoint2.New(amount * washSpeed * ContaminationComponent.VolumeToLevel);
            var toRemove = FixedPoint2.Min(dirt, existingSol.Volume);
            if (toRemove > FixedPoint2.Zero)
                existingSol.SplitSolution(toRemove);

            // <see cref="Solution.SplitSolution"/> does not raise
            // <see cref="SolutionChangedEvent"/>, so the level mirror does not run on its own.
            comp.Level = ContaminationRules.GetLevelForVolume(existingSol.Volume);
        }
        else
        {
            comp.Level = newLevel;
        }

        comp.Phase = ContaminationRules.GetPhase(comp.Level);

        if (comp.Level <= 0f)
        {
            RemoveForensicDna(ent.Owner, comp.Dna);
            comp.Dna.Clear();
            comp.Reagents.Clear();
            comp.Phase = ContaminationPhase.Clean;
        }

        Dirty(ent.Owner, comp);
        return true;
    }

    /// <summary>
    /// Cleans contamination off an entity using a cleaning reagent that is really present.
    /// </summary>
    /// <param name="ent">The contaminated entity.</param>
    /// <param name="amount">Contamination units to remove.</param>
    /// <param name="reagent">The cleaning reagent, for example water.</param>
    /// <param name="reagentAmount">How much of the cleaning reagent is available, in reagent units.</param>
    /// <remarks>
    /// The cleaning reagent is mixed into the contamination solution and the standard chemistry
    /// pipeline runs over the mixture, so a reagent on the stain reacts with the cleaner exactly
    /// as its <see cref="ReactionPrototype"/> describes. The cleaner itself is removed afterwards,
    /// while the reaction products stay behind as the residue the wash leaves on the item.
    /// </remarks>
    public bool TryWashWithReagent(
        Entity<ContaminationComponent?> ent,
        float amount,
        ProtoId<ReagentPrototype> reagent,
        FixedPoint2 reagentAmount)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f || ent.Comp.Level <= 0f)
            return false;

        var comp = ent.Comp;
        EnsureMetadata(ent.Owner, comp);

        if (reagentAmount <= FixedPoint2.Zero)
            return TryWash(ent, amount);

        // The amount of dirt the wash takes off is scaled by the surface's wash speed, so a soft
        // surface keeps its stain longer than a hard one.
        var washSpeed = ContaminationRules.GetProfile(comp.Surface).WashSpeed;
        var dirtBudget = FixedPoint2.New(amount * washSpeed * ContaminationComponent.VolumeToLevel);

        // Snapshot the reagents that make up the dirt. Whatever the wash turns them into through a
        // reaction is the residue that stays behind; the dirt itself is what the wash removes.
        Dictionary<string, FixedPoint2> dirtReagents = new();
        if (_solutions.ResolveSolution(ent.Owner, ContaminationComponent.SolutionId, ref ent.Comp.Solution, out var existingSol)
            && existingSol != null)
        {
            foreach (var (id, quantity) in existingSol.Contents)
                dirtReagents[id.Prototype] = dirtReagents.GetValueOrDefault(id.Prototype) + quantity;
        }

        var cleaner = new Solution();
        cleaner.AddReagent(reagent, reagentAmount);

        if (existingSol != null)
        {
            // Mix the cleaner into the contamination solution.
            // <see cref="Solution.AddSolution"/> does not raise
            // <see cref="SolutionChangedEvent"/>, so we control exactly when the reactions run.
            existingSol.AddSolution(cleaner, ProtoMan);

            // Trigger the standard reaction pipeline so any reactions between the dirt and the
            // cleaner (potassium and water, for example) run to completion.
            _solutions.UpdateChemicals(ent.Comp.Solution!.Value);

            // The used-up cleaner goes down the drain.
            var leftover = existingSol.GetTotalPrototypeQuantity(reagent);
            if (leftover > FixedPoint2.Zero)
                existingSol.RemoveReagent(reagent, leftover, ignoreReagentData: true);
        }

        // Remove the dirt that was washed off. Only the reagents that were on the item before the
        // wash are removed, so a reaction product stays behind as the new residue.
        var budget = dirtBudget;
        if (existingSol != null)
        {
            foreach (var (dirtReagent, quantity) in dirtReagents)
            {
                if (budget <= FixedPoint2.Zero)
                    break;

                var toRemove = FixedPoint2.Min(budget, quantity);
                if (toRemove <= FixedPoint2.Zero)
                    continue;

                // The reagent data (for example the DNA strand carried by blood) is not part of
                // the identity of the reagent here, so it is ignored when matching.
                existingSol.RemoveReagent(dirtReagent, toRemove, ignoreReagentData: true);
                budget -= toRemove;
            }

            _solutions.UpdateChemicals(ent.Comp.Solution!.Value);

            // <see cref="Solution.RemoveReagent"/> does not raise
            // <see cref="SolutionChangedEvent"/>, so the level mirror does not run on its own.
            comp.Level = ContaminationRules.GetLevelForVolume(existingSol.Volume);
        }
        else
        {
            // No solution to clean: fall back to the plain level arithmetic.
            comp.Level = Math.Max(0f, comp.Level - amount * washSpeed);
        }

        comp.Phase = ContaminationRules.GetPhase(comp.Level);

        if (comp.Level <= 0f)
        {
            RemoveForensicDna(ent.Owner, comp.Dna);
            comp.Dna.Clear();
            comp.Reagents.Clear();
            comp.Phase = ContaminationPhase.Clean;
        }

        Dirty(ent.Owner, comp);
        return true;
    }

    /// <summary>
    /// Reagent whose colour best matches the blended stain, used when a track has to name the
    /// substance it was left by.
    /// </summary>
    public ProtoId<ReagentPrototype>? GetAppearanceReagent(ContaminationComponent contamination)
    {
        if (contamination.Reagents.Count == 0)
            return null;

        ProtoId<ReagentPrototype>? best = null;
        var bestDistance = float.MaxValue;

        foreach (var reagent in contamination.Reagents)
        {
            if (!ProtoMan.TryIndex(reagent, out var prototype))
                continue;

            var colour = prototype.SubstanceColor;
            var dr = colour.R - contamination.StainColor.R;
            var dg = colour.G - contamination.StainColor.G;
            var db = colour.B - contamination.StainColor.B;
            var distance = dr * dr + dg * dg + db * db;

            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = reagent;
        }

        return best;
    }

    /// <summary>
    /// Hook used by the server system to push a reagent into the underlying contamination solution
    /// through the standard chemistry system. Adding through <see cref="AddSolution"/> triggers
    /// <c>UpdateChemicals</c>, which means reactions such as potassium + water can fire on the
    /// contamination itself.
    /// </summary>
    protected virtual void AddReagentToSolution(
        EntityUid uid,
        ProtoId<ReagentPrototype> reagent,
        float amount,
        IReadOnlyCollection<string>? dna = null)
    {
    }

    /// <summary>
    /// Server-side refresh hook. The base implementation does nothing; the server system uses it to
    /// update the reagent/dna metadata from the actual solution contents whenever it changes.
    /// </summary>
    protected virtual void OnContaminationSolutionChanged(Entity<ContaminationComponent> ent)
    {
    }

    /// <summary>
    /// Exposes the visual level derived from a solution. Public so the server system can apply it
    /// after the chemistry system has done its work.
    /// </summary>
    public void SyncLevelFromSolution(Entity<ContaminationComponent> ent, FixedPoint2 volume)
    {
        var newLevel = ContaminationRules.GetLevelForVolume(volume);
        if (MathHelper.CloseTo(newLevel, ent.Comp.Level))
            return;

        ent.Comp.Level = newLevel;
        ent.Comp.Phase = ContaminationRules.GetPhase(newLevel);
        Dirty(ent.Owner, ent.Comp);
    }

    /// <summary>
    /// Convenience accessor: returns the contamination solution entity, or null when the entity is
    /// clean. Uses the standard <see cref="SharedSolutionContainerSystem.ResolveSolution"/> so the
    /// caller does not need to know whether the solution lives on the entity itself or on a child
    /// managed by <see cref="SolutionManagerComponent"/>.
    /// </summary>
    public Entity<SolutionComponent>? GetContaminationSolution(EntityUid uid)
    {
        Entity<SolutionComponent>? solution = null;
        if (!_solutions.ResolveSolution(uid, ContaminationComponent.SolutionId, ref solution, out _))
            return null;

        return solution;
    }

    private void AddForensicDna(EntityUid uid, string dna)
    {
        var forensics = EnsureComp<ForensicsComponent>(uid);
        if (!forensics.DNAs.Add(dna))
            return;

        Dirty(uid, forensics);
    }

    private void RemoveForensicDna(EntityUid uid, IEnumerable<string> dna)
    {
        if (dna is not ICollection<string> { Count: > 0 } strands)
            return;

        if (!TryComp<ForensicsComponent>(uid, out var forensics))
            return;

        var removed = false;
        foreach (var strand in strands)
            removed |= forensics.DNAs.Remove(strand);

        if (removed)
            Dirty(uid, forensics);
    }
}
