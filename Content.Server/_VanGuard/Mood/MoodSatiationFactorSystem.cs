using Content.Shared._VanGuard.Mood;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     Turns hunger and thirst bands into mood factors. The thresholds come from the
///     satiation prototypes, so species with custom hunger curves keep working without code
///     changes. No mood effect is added for "okay", "overfed" or "overhydrated" states.
/// </summary>
public sealed partial class MoodSatiationFactorSystem : EntitySystem
{
    [Dependency] private MoodSystem _mood = default!;
    [Dependency] private SatiationSystem _satiation = default!;

    private static readonly ProtoId<MoodCategoryPrototype> HungerCategory = "VGMoodHunger";
    private static readonly ProtoId<MoodCategoryPrototype> ThirstCategory = "VGMoodThirst";

    private static readonly Dictionary<SatiationValue, string> HungerEffects = new()
    {
        ["Peckish"] = "VGMoodHungerPeckish",
        ["Starving"] = "VGMoodHungerStarving",
    };

    private static readonly Dictionary<SatiationValue, string> ThirstEffects = new()
    {
        ["Thirsty"] = "VGMoodThirstThirsty",
        ["Parched"] = "VGMoodThirstParched",
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MoodComponent, SatiationUpdateEvent>(OnSatiationUpdated);
        SubscribeLocalEvent<SatiationComponent, ComponentRemove>(OnSatiationRemoved);
        SubscribeLocalEvent<MoodReevaluateEvent>(OnReevaluate);
    }

    private void OnSatiationUpdated(Entity<MoodComponent> entity, ref SatiationUpdateEvent args)
    {
        if (args.Type == SatiationSystem.Hunger || args.Type == SatiationSystem.Thirst)
            Reevaluate(entity.Owner);
    }

    private void OnSatiationRemoved(Entity<SatiationComponent> entity, ref ComponentRemove args)
    {
        RemoveCategory(entity.Owner, HungerCategory);
        RemoveCategory(entity.Owner, ThirstCategory);
    }

    private void OnReevaluate(MoodReevaluateEvent args)
    {
        Reevaluate(args.Target);
    }

    private void Reevaluate(EntityUid uid)
    {
        if (!HasComp<MoodComponent>(uid))
            return;

        if (!TryComp<SatiationComponent>(uid, out var satiation))
        {
            RemoveCategory(uid, HungerCategory);
            RemoveCategory(uid, ThirstCategory);
            return;
        }

        SetCategoryEffect(
            uid,
            HungerCategory,
            GetTarget((uid, satiation), SatiationSystem.Hunger, HungerEffects));

        SetCategoryEffect(
            uid,
            ThirstCategory,
            GetTarget((uid, satiation), SatiationSystem.Thirst, ThirstEffects));
    }

    private ProtoId<MoodEffectPrototype>? GetTarget(
        Entity<SatiationComponent> entity,
        ProtoId<SatiationTypePrototype> type,
        Dictionary<SatiationValue, string> effects)
    {
        if (!_satiation.TryGetValueByThreshold(entity, type, effects, out var result, out _, out _) || result == null)
            return null;

        return new ProtoId<MoodEffectPrototype>(result);
    }

    private void SetCategoryEffect(
        EntityUid uid,
        ProtoId<MoodCategoryPrototype> category,
        ProtoId<MoodEffectPrototype>? target)
    {
        var current = _mood.GetActiveEffect(uid, category);
        if (current == target)
            return;

        if (target is { } effect)
            _mood.TryAddEffect(uid, effect);
        else if (current is { } active)
            _mood.RemoveEffect(uid, active);
    }

    private void RemoveCategory(EntityUid uid, ProtoId<MoodCategoryPrototype> category)
    {
        var current = _mood.GetActiveEffect(uid, category);
        if (current is { } active)
            _mood.RemoveEffect(uid, active);
    }
}
