// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
using Content.Shared.Weapons.Hitscan.Events;

namespace Content.Server._VanGuard.Blood;

/// <summary>
/// Feeds hitscan damage into VanGuard's existing BloodSplatSystem. StarLight's
/// equivalent is a decal-only spray; this keeps VanGuard's DNA, reagent, puddle
/// and cleaning integration.
/// </summary>
public sealed partial class HitscanBloodSplatSystem : EntitySystem
{
    [Dependency] private BloodSplatSystem _splats = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HitscanDamageDealtEvent>(OnHitscanDamage);
    }

    private void OnHitscanDamage(ref HitscanDamageDealtEvent args)
    {
        if (args.DamageDealt.GetTotal().Float() < 10f)
            return;

        _splats.TrySplatter(args.Target);
    }
}
