using System.Globalization;
using System.Linq;
using Content.Server.Chat.Managers;
using Content.Shared._VanGuard.Mood;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Mood;

/// <summary>
///     Player-facing side of the mood aggregate: the HUD alert, the chat breakdown and the
///     self-examine line. It contains no mood rules; the aggregate is owned by <see cref="MoodSystem"/>.
/// </summary>
public sealed partial class MoodAlertSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MoodSystem _mood = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<AlertCategoryPrototype> MoodAlertCategory = "VGMood";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MoodBandChangedEvent>(OnBandChanged);
        SubscribeLocalEvent<MoodComponent, ComponentRemove>(OnRemoved);
        SubscribeLocalEvent<MoodComponent, ShowMoodDetailsEvent>(OnShowDetails);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MoodComponent, ExaminedEvent>(OnExamined);
    }

    private void OnBandChanged(MoodBandChangedEvent args)
    {
        if (!TryComp<MoodComponent>(args.Target, out var mood))
            return;

        RefreshAlert((args.Target, mood));
    }

    private void RefreshAlert(Entity<MoodComponent> entity)
    {
        if (_mobState.IsDead(entity.Owner))
        {
            _alerts.ClearAlertCategory(entity.Owner, MoodAlertCategory);
            return;
        }

        if (!_mood.TryGetCurrentBand(entity, out var band) || band == null)
        {
            _alerts.ClearAlertCategory(entity.Owner, MoodAlertCategory);
            return;
        }

        _alerts.ShowAlert(entity.Owner, band.Alert);
    }

    private void OnRemoved(Entity<MoodComponent> entity, ref ComponentRemove args)
    {
        _alerts.ClearAlertCategory(entity.Owner, MoodAlertCategory);
    }

    private void OnShowDetails(Entity<MoodComponent> entity, ref ShowMoodDetailsEvent args)
    {
        if (_mobState.IsDead(entity.Owner) ||
            !_players.TryGetSessionByEntity(args.User, out var session) ||
            !_mood.TryGetCurrentBand(entity, out var band) ||
            band == null)
        {
            return;
        }

        var header = Loc.GetString(
            "vg-mood-chat-header",
            ("band", Loc.GetString(band.Name)),
            ("description", Loc.GetString(band.Description)));

        SendLine(session, header, $"[color={band.Color.ToHex()}][bold]{header}[/bold][/color]");

        var effects = _mood.GetVisibleEffects(entity);
        if (effects.Count == 0)
        {
            var empty = Loc.GetString("vg-mood-no-factors");
            SendLine(session, empty, $"[color=#8A96A3]{empty}[/color]");
        }
        else
        {
            foreach (var effect in effects.OrderByDescending(e => e.Contribution))
            {
                if (!_prototypes.TryIndex(effect.Effect, out var prototype))
                    continue;

                var value = effect.Contribution.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture);
                var text = effect.Remaining is { } remaining
                    ? Loc.GetString(
                        "vg-mood-chat-effect-timed",
                        ("name", Loc.GetString(prototype.Name)),
                        ("value", value),
                        ("remaining", FormatRemaining(remaining)),
                        ("description", Loc.GetString(prototype.Description)))
                    : Loc.GetString(
                        "vg-mood-chat-effect",
                        ("name", Loc.GetString(prototype.Name)),
                        ("value", value),
                        ("description", Loc.GetString(prototype.Description)));

                var color = effect.Contribution >= 0f ? "#7AD17A" : "#E07A7A";
                SendLine(session, text, $"[color={color}]{text}[/color]");
            }
        }

        args.Handled = true;
    }

    private void SendLine(ICommonSession session, string plain, string markup)
    {
        _chat.ChatMessageToOne(
            ChatChannel.Emotes,
            plain,
            markup,
            EntityUid.Invalid,
            false,
            session.Channel);
    }

    private static string FormatRemaining(TimeSpan remaining)
    {
        return remaining.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || !TryComp<MoodComponent>(args.Target, out _))
            return;

        _alerts.ClearAlertCategory(args.Target, MoodAlertCategory);
    }

    private void OnExamined(Entity<MoodComponent> entity, ref ExaminedEvent args)
    {
        if (args.Examiner != args.Examined)
            return;

        if (!_mood.TryGetCurrentBand(entity, out var band) || band == null)
            return;

        args.PushMarkup(Loc.GetString(
            "vg-mood-examine-self",
            ("band", Loc.GetString(band.Name))));
    }
}
