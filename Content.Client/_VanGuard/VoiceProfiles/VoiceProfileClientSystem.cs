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

    public void Randomize(string sex)
        => RaiseNetworkEvent(new RandomizeVoiceProfileEvent { Sex = sex });

    public void ConfigureDraft(string draftVoiceId, VoiceProfileRecipeData recipe)
        => RaiseNetworkEvent(new ConfigureVoiceProfileDraftEvent { DraftVoiceId = draftVoiceId, Recipe = recipe });

    public void BeginEdit(int slot)
        => RaiseNetworkEvent(new BeginEditVoiceProfileSlotEvent { Slot = slot });

    public void Save(string draftVoiceId, int slot = -1, bool replace = false)
        => RaiseNetworkEvent(new SaveVoiceProfileEvent { DraftVoiceId = draftVoiceId, Slot = slot, Replace = replace });

    public void DiscardDraft(string draftVoiceId)
        => RaiseNetworkEvent(new DiscardVoiceProfileDraftEvent { DraftVoiceId = draftVoiceId });

    public void Delete(int slot)
        => RaiseNetworkEvent(new DeleteVoiceProfileSlotEvent { Slot = slot });

    public void Preview(string voiceId)
    {
        IoCManager.Resolve<IEntitySystemManager>()
            .GetEntitySystem<TTSSystem>()
            .RequestPreviewTTS(voiceId);
    }
}
