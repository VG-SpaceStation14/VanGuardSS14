using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Missing vital organs have consequences: no heart/lungs causes asphyxiation, no liver or
///     kidneys causes toxin buildup, and a missing brain is fatal.
/// </summary>
public sealed partial class OrganFailureSystem : EntitySystem
{
    private static readonly ProtoId<OrganCategoryPrototype> Heart = "Heart";
    private static readonly ProtoId<OrganCategoryPrototype> Lungs = "Lungs";
    private static readonly ProtoId<OrganCategoryPrototype> Liver = "Liver";
    private static readonly ProtoId<OrganCategoryPrototype> Kidneys = "Kidneys";
    private static readonly ProtoId<OrganCategoryPrototype> Brain = "Brain";

    private static readonly ProtoId<DamageTypePrototype> Asphyxiation = "Asphyxiation";
    private static readonly ProtoId<DamageTypePrototype> Poison = "Poison";

    private const float Interval = 2f;

    [Dependency] private AnatomySystem _anatomy = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private float _accumulator;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < Interval)
            return;

        _accumulator = 0f;

        var query = EntityQueryEnumerator<MedicalAnatomyComponent, BodyComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out _, out var body, out _))
        {
            if (body.Organs == null || _mobState.IsDead(uid))
                continue;

            if (!_anatomy.TryGetOrganInPart(uid, "Torso", Heart, out _)
                || !_anatomy.TryGetOrganInPart(uid, "Torso", Lungs, out _))
            {
                Hurt(uid, Asphyxiation, 4);
            }

            if (!_anatomy.TryGetOrganInPart(uid, "Torso", Liver, out _)
                || !_anatomy.TryGetOrganInPart(uid, "Torso", Kidneys, out _))
            {
                Hurt(uid, Poison, 2);
            }

            if (!_anatomy.TryGetOrganInPart(uid, "Head", Brain, out _))
            {
                Hurt(uid, Asphyxiation, 8);
                _mobState.ChangeMobState(uid, MobState.Dead);
            }
        }
    }

    private void Hurt(EntityUid body, ProtoId<DamageTypePrototype> type, float amount)
    {
        var damage = new DamageSpecifier(ProtoMan.Index(type), FixedPoint2.New(amount));
        _damageable.TryChangeDamage(body, damage, ignoreResistances: true);
    }
}
