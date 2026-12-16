using Content.Shared._VanGuard.Mood;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     Gives short-lived positive factors for the existing hug and pet interactions. The
///     interaction system itself is untouched; this adapter only listens to its success event.
/// </summary>
public sealed partial class MoodSocialFactorSystem : EntitySystem
{
    [Dependency] private MoodSystem _mood = default!;

    private const string HugSuccessString = "hugging-success-generic";
    private const string PetSuccessPrefix = "petting-success-";
    private static readonly ProtoId<MoodEffectPrototype> HugEffect = "VGMoodHug";
    private static readonly ProtoId<MoodEffectPrototype> PetEffect = "VGMoodPet";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStateComponent, InteractionSuccessEvent>(OnInteractionSuccess);
    }

    private void OnInteractionSuccess(
        Entity<MobStateComponent> entity,
        ref InteractionSuccessEvent args)
    {
        if (!TryComp<InteractionPopupComponent>(entity, out var popup))
            return;

        var successString = popup.InteractSuccessString;
        if (successString == HugSuccessString)
        {
            _mood.TryAddEffect(entity.Owner, HugEffect);
        }
        else if (successString != null &&
                 successString.StartsWith(PetSuccessPrefix, StringComparison.Ordinal))
        {
            _mood.TryAddEffect(args.User, PetEffect);
        }
    }
}
