using System.Linq;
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
    ];

    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<ContaminationComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Level < 0.05f)
            return;

        if (ent.Comp.Reagents.Count == 0)
        {
            args.PushMarkup(Loc.GetString("contamination-examine", ("entity", ent.Owner)));
            return;
        }

        var names = string.Join(", ", ent.Comp.Reagents.Select(reagent => ProtoMan.Index(reagent).LocalizedName));
        args.PushMarkup(Loc.GetString("contamination-examine-stained", ("entity", ent.Owner), ("reagents", names)));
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

        foreach (var slot in slots ?? StainableSlots)
        {
            if (!_inventory.TryGetSlotEntity(wearer, slot, out var item))
                continue;

            var contamination = EnsureComp<ContaminationComponent>(item.Value);
            TryAddContamination((item.Value, contamination), amount, color, reagent, dna);
        }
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
