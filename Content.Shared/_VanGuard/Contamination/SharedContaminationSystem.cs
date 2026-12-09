using Content.Shared.Examine;

namespace Content.Shared._VanGuard.Contamination;

/// <summary>
/// Shared API for the contamination state. Sources and step handling live in
/// <see cref="Content.Server._VanGuard.Contamination.ContaminationSystem"/>.
/// </summary>
public abstract partial class SharedContaminationSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<ContaminationComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.Level < 0.05f)
            return;

        args.PushMarkup(Loc.GetString("contamination-examine", ("entity", ent.Owner)));
    }

    public float GetContamination(Entity<ContaminationComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) ? ent.Comp.Level : 0f;
    }

    public Color GetStainColor(Entity<ContaminationComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) ? ent.Comp.StainColor : Color.Gray;
    }

    /// <summary>
    /// Adds a stain of the given colour to an entity.
    /// </summary>
    /// <remarks>
    /// Stains are blended by weight so that a bloodied entity that later crawls through oil ends up
    /// with a mixed colour instead of whichever stain happened last.
    /// </remarks>
    public bool TryAddContamination(Entity<ContaminationComponent?> ent, float amount, Color color)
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
        return true;
    }

    /// <summary>
    /// Washes contamination off an entity. <paramref name="amount"/> is in contamination units.
    /// </summary>
    public bool TryWash(Entity<ContaminationComponent?> ent, float amount)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f || ent.Comp.Level <= 0f)
            return false;

        ent.Comp.Level = Math.Max(0f, ent.Comp.Level - amount);
        return true;
    }
}
