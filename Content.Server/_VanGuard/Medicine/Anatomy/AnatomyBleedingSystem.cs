using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Aggregates bleeding of all body parts into the upstream bloodstream, and decays part
///     bleeding over time.
/// </summary>
/// <remarks>
///     The bloodstream stays the owner of blood volume, blood loss damage, puddles and alerts.
///     Parts only decide how much the body bleeds, which makes tourniquets and bandages local.
/// </remarks>
public sealed partial class AnatomyBleedingSystem : EntitySystem
{
    [Dependency] private AnatomySystem _anatomy = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private const float UpdateInterval = 1f;
    private float _accumulator;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < UpdateInterval)
            return;

        var dt = _accumulator;
        _accumulator = 0f;

        var query = EntityQueryEnumerator<MedicalAnatomyComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var anatomy, out var bloodstream))
        {
            if (!_anatomy.EnsureAnatomy(uid, out anatomy))
                continue;

            var profile = anatomy.Profile is { } profileId ? _proto.Index(profileId) : null;
            if (profile == null)
                continue;

            var total = 0f;

            foreach (var (_, organ, part) in _anatomy.EnumerateParts(uid))
            {
                var partProto = _proto.Index(part.Part);
                if (part.Severed || !partProto.Bleedable)
                    continue;

                if (part.BleedRate > 0f)
                {
                    var decay = profile.BleedDecayPerSecond * dt;
                    var next = Math.Max(0f, part.BleedRate - decay);
                    if (Math.Abs(next - part.BleedRate) > 0.001f)
                    {
                        part.BleedRate = next;
                        Dirty(organ, part);
                    }
                }

                if (!part.BleedSuppressed)
                    total += part.BleedRate;
            }

            total = Math.Clamp(total, 0f, bloodstream.MaxBleedAmount);

            var diff = total - bloodstream.BleedAmount;
            if (Math.Abs(diff) > 0.01f)
                _bloodstream.TryModifyBleedAmount(uid, diff);
        }
    }
}
