// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
// ReSharper disable CheckNamespace
namespace Content.Shared.Explosion;

public sealed partial class ExplosionPrototype
{
    [DataField("smokeAmountMultiplier")]
    public float SmokeAmountMultiplier = 1f;

    [DataField("smokeUntilExplosionFinished")]
    public bool SmokeUntilExplosionFinished;
}
