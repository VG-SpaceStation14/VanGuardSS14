using Content.Shared.Examine;
using Robust.Shared.Timing;

namespace Content.Shared._VanGuard.Wetness;

/// <summary>
/// Shared API for the wetness state. Server-only behaviour (drying ticks, fire) lives in
/// <see cref="Content.Server._VanGuard.Wetness.WetnessSystem"/>.
/// </summary>
public abstract partial class SharedWetnessSystem : EntitySystem
{
    /// <summary>
    /// How often wetness drains. One second keeps a 90 second dry-out smooth while limiting how
    /// often the networked visual bucket can change.
    /// </summary>
    public static readonly TimeSpan DryingInterval = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WetnessComponent, ExaminedEvent>(OnExamined);
    }

    public float GetWetness(Entity<WetnessComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) ? ent.Comp.Level : 0f;
    }

    /// <summary>
    /// Adds wetness to an entity. Returns false when the entity cannot be wet or nothing was added.
    /// </summary>
    public virtual bool TryAddWetness(Entity<WetnessComponent?> ent, float amount)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f)
            return false;

        return SetWetness((ent.Owner, ent.Comp), ent.Comp.Level + amount);
    }

    /// <summary>
    /// Removes wetness from an entity, e.g. when drying off with a towel.
    /// </summary>
    public bool TryDry(Entity<WetnessComponent?> ent, float amount)
    {
        if (!Resolve(ent, ref ent.Comp, false) || amount <= 0f || ent.Comp.Level <= 0f)
            return false;

        return SetWetness((ent.Owner, ent.Comp), ent.Comp.Level - amount);
    }

    /// <summary>
    /// Sets the wetness level, clamping it and updating the networked visual bucket.
    /// </summary>
    /// <returns>True when the level actually changed.</returns>
    public bool SetWetness(Entity<WetnessComponent?> ent, float level)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var clamped = Math.Clamp(level, 0f, WetnessComponent.MaxLevel);
        if (MathHelper.CloseTo(clamped, ent.Comp.Level))
            return false;

        ent.Comp.Level = clamped;

        // Wetting resets the drying timer, so a mob that keeps getting splashed never dries mid-splash.
        if (clamped > 0f)
            ent.Comp.NextDrying = _timing.CurTime + DryingInterval;

        var visual = WetnessLevelHelpers.FromLevel(clamped);
        if (visual == ent.Comp.VisualLevel)
            return true;

        ent.Comp.VisualLevel = visual;
        Dirty(ent.Owner, ent.Comp);
        return true;
    }

    private void OnExamined(Entity<WetnessComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.VisualLevel == WetnessLevel.Dry)
            return;

        var key = ent.Comp.VisualLevel switch
        {
            WetnessLevel.Damp => "wetness-examine-damp",
            WetnessLevel.Wet => "wetness-examine-wet",
            WetnessLevel.Soaked => "wetness-examine-soaked",
            _ => "wetness-examine-drenched",
        };

        args.PushMarkup(Loc.GetString(key, ("entity", ent.Owner)));
    }

    /// <summary>
    /// Returns true when the entity is wet enough for water to put out a fire on it.
    /// </summary>
    public bool IsSoakedEnoughToExtinguish(Entity<WetnessComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false)
               && ent.Comp.Level >= ent.Comp.ExtinguishThreshold;
    }

}
