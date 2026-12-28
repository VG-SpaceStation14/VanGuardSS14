using System;
using Content.Client.Corvax.TTS;
using Content.Shared._VanGuard.VoiceProfiles;
using Robust.Shared.IoC;

namespace Content.Client._VanGuard.VoiceProfiles;

/// <summary>
///     Thin client-side transport and state cache for the voice profile UI.
///     All gameplay decisions remain on the server.
/// </summary>
public sealed partial class VoiceProfileClientSystem : EntitySystem
{
    public VoiceProfileStateEvent? State { get; private set; }
    public event Action<VoiceProfileStateEvent>? StateUpdated;

    [SubscribeNetworkEvent]
    private void OnState(VoiceProfileStateEvent ev)
    {
        State = ev;
        StateUpdated?.Invoke(ev);
    }

    public void RequestState()
        => RaiseNetworkEvent(new RequestVoiceProfileStateEvent());

    public void Randomize(string? sex = null)
        => RaiseNetworkEvent(new RandomizeVoiceProfileEvent { Sex = sex ?? string.Empty });

    public void Configure(VoiceProfileRecipeData recipe)
        => RaiseNetworkEvent(new ConfigureVoiceProfileEvent { Recipe = recipe });

    public void SavePreset(string legacyVoiceId, int slot = -1)
        => RaiseNetworkEvent(new SaveVoiceProfilePresetEvent
        {
            Slot = slot,
            LegacyVoiceId = legacyVoiceId,
        });

    public void ApplyPreset(int slot)
        => RaiseNetworkEvent(new ApplyVoiceProfilePresetEvent { Slot = slot });

    public void RenamePreset(int slot, string name)
        => RaiseNetworkEvent(new RenameVoiceProfilePresetEvent { Slot = slot, Name = name });

    public void DeletePreset(int slot)
        => RaiseNetworkEvent(new DeleteVoiceProfilePresetEvent { Slot = slot });

    public void Preview(string voiceId)
    {
        IoCManager.Resolve<IEntitySystemManager>()
            .GetEntitySystem<TTSSystem>()
            .RequestPreviewTTS(voiceId);
    }
}
