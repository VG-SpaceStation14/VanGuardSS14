using Robust.Shared.GameStates;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.ViewVariables;

namespace Content.Shared.Corvax.TTS;

/// <summary>
/// Apply TTS for entity chat say messages
/// </summary>
[RegisterComponent, NetworkedComponent]
// ReSharper disable once InconsistentNaming
public sealed partial class TTSComponent : Component
{
    /// <summary>
    /// Prototype of used voice for TTS.
    /// </summary>
    [DataField("voice"), ViewVariables(VVAccess.ReadWrite)]
    // VG-Tweak Start
    public ProtoId<TTSVoicePrototype>? VoicePrototypeId { get; set; } = "Aidar";
    // VG-Tweak End

    /// <summary>
    /// Строковое представление <see cref="VoicePrototypeId"/> для ручного ввода и сброса голоса в null через View Variables.
    /// Пустая строка или пробелы сбрасывают голос, несуществующий ID игнорируется.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public string? VoiceId
    {
        get => VoicePrototypeId?.Id;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                VoicePrototypeId = null;
                return;
            }

            var id = new ProtoId<TTSVoicePrototype>(value.Trim());
            if (IoCManager.Resolve<IPrototypeManager>().HasIndex(id))
                VoicePrototypeId = id;
        }
    }

    // VG-Tweak Start
    /// <summary>
    /// Effect applied to the voice (e.g., "Robot", "Echo").
    /// </summary>
    [DataField("effect")]
    public string Effect { get; set; } = string.Empty;

    /// <summary>
    /// Optional immutable VanGuard voice profile.  When set, TTS resolves the
    /// recipe by id.  The legacy prototype above remains the fallback.
    /// </summary>
    [DataField("voiceProfile"), ViewVariables(VVAccess.ReadWrite)]
    public string? VoiceProfileId { get; set; }

    /// <summary>
    /// Legacy prototype that accompanied the custom profile when it was
    /// applied.  If another system changes VoicePrototypeId later, the custom
    /// profile is considered overridden.
    /// </summary>
    [DataField("voiceProfileFallback")]
    public ProtoId<TTSVoicePrototype>? VoiceProfileFallbackId { get; set; }
    // VG-Tweak End
}
