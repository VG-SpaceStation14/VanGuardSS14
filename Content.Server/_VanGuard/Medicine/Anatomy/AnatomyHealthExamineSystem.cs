using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.HealthExaminable;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.Server._VanGuard.Medicine.Anatomy;

/// <summary>
///     Adds the localized condition of every supported body part to the vanilla examine health
///     verb. Missing limbs are listed explicitly instead of silently disappearing from the report.
/// </summary>
public sealed partial class AnatomyHealthExamineSystem : EntitySystem
{
    [Dependency] private AnatomyStatusSystem _anatomyStatus = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MedicalAnatomyComponent, HealthBeingExaminedEvent>(OnHealthExamined);
    }

    private void OnHealthExamined(Entity<MedicalAnatomyComponent> ent, ref HealthBeingExaminedEvent args)
    {
        if (!_anatomyStatus.TryGetStatuses(ent, out var statuses) || statuses.Count == 0)
            return;

        var message = args.Message;

        message.PushNewline();
        message.AddMarkupOrThrow(Loc.GetString("vg-health-examine-header"));

        foreach (var status in statuses)
        {
            var name = Loc.GetString($"vg-anatomy-part-{status.Part.ToLowerInvariant()}");
            var condition = AnatomyData.GetCondition(status.Present, status.Integrity, status.MaxIntegrity);
            var color = AnatomyData.GetConditionColor(condition);

            message.PushNewline();
            message.AddText("- ");
            message.PushColor(color);
            message.AddText($"{name}: ");

            if (status.Present)
            {
                var percent = status.MaxIntegrity <= 0f
                    ? 0
                    : (int) MathF.Round(Math.Clamp(status.Integrity / status.MaxIntegrity, 0f, 1f) * 100f);
                message.AddText($"{percent}% {Loc.GetString(AnatomyData.GetConditionLoc(condition))}");
            }
            else
            {
                message.AddText(Loc.GetString(AnatomyData.GetConditionLoc(condition)));
            }

            if (status.Bleeding)
                message.AddText($", {Loc.GetString("vg-anatomy-status-bleeding")}");
            if (status.Fractured)
                message.AddText($", {Loc.GetString("vg-anatomy-status-fractured")}");

            message.Pop();
        }
    }
}
