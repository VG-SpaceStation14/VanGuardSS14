using System.Linq;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;

namespace Content.Shared._VanGuard.Contamination;

/// <summary>
/// Shared API for the contamination state. Sources live in
/// <see cref="Content.Server._VanGuard.Contamination.ContaminationSystem"/>.
/// </summary>
public abstract partial class SharedContaminationSystem : EntitySystem
{
    /// <summary>
    /// Slots that get stained together with their wearer.
    /// </summary>
    public static readonly string[] StainableSlots =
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

    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ExaminedEvent>(OnExamined);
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
            if (ent.Comp.Reagents.Count == 0)
            {
                args.PushMarkup(Loc.GetString("contamination-examine", ("entity", ent.Owner)));
            }
            else
            {
                args.PushMarkup(Loc.GetString("contamination-examine-stained",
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

        foreach (var slot in StainableSlots)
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
    /// Adds a stain of the given colour to an entity.
    /// </summary>
    /// <remarks>
    /// Stains are blended by weight so that a bloodied entity that later crawls through oil ends up
    /// with a mixed colour instead of whichever stain happened last. When a reagent and its DNA are
    /// passed in, they are remembered so that the stain can be investigated and later washed away.
    /// </remarks>
    public bool TryAddContamination(
        Entity<ContaminationComponent?> ent,
        float amount,
        Color color,
        ProtoId<ReagentPrototype>? reagent = null,
        IReadOnlyCollection<string>? dna = null)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f)
            return false;

        var comp = ent.Comp;
        var total = comp.Level + amount;

        if (total <= 0f)
            return false;

        comp.StainColor = comp.Level <= 0f
            ? color
            : Color.InterpolateBetween(comp.StainColor, color, amount / total);

        comp.Level = Math.Clamp(total, 0f, ContaminationComponent.MaxLevel);

        if (reagent != null)
            comp.Reagents.Add(reagent.Value);

        if (dna != null)
        {
            foreach (var strand in dna)
            {
                if (!comp.Dna.Add(strand))
                    continue;

                AddForensicDna(ent.Owner, strand);
            }
        }

        Dirty(ent.Owner, comp);
        return true;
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
        string[]? slots = null)
    {
        if (amount <= 0f)
            return;

        var covered = GetCoveredFlags(wearer);

        foreach (var slot in slots ?? StainableSlots)
        {
            if (!_inventory.TryGetSlotEntity(wearer, slot, out var item))
                continue;

            var factor = GetCoverageFactor(slot, covered);
            if (factor <= 0f)
                continue;

            var contamination = EnsureComp<ContaminationComponent>(item.Value);
            TryAddContamination((item.Value, contamination), amount * factor, color, reagent, dna);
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
    /// Washes contamination off an entity. <paramref name="amount"/> is in contamination units.
    /// </summary>
    /// <remarks>
    /// Washing a stain away also removes the DNA evidence that came with it, which is what makes
    /// cleaning up after a crime meaningful.
    /// </remarks>
    public bool TryWash(Entity<ContaminationComponent?> ent, float amount)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f || ent.Comp.Level <= 0f)
            return false;

        var comp = ent.Comp;
        comp.Level = Math.Max(0f, comp.Level - amount);

        if (comp.Level <= 0f)
        {
            RemoveForensicDna(ent.Owner, comp.Dna);
            comp.Dna.Clear();
            comp.Reagents.Clear();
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
