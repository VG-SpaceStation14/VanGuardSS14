using Robust.Shared.Serialization;

namespace Content.Shared.PDA
{
    [Serializable, NetSerializable]
    public enum PdaVisuals
    {
        IdCardInserted,
        PdaType,
        // VG-PDAScreens Start
        ScreenOn, // Whether the PDA screen is currently on (PDA is powered). When false, the screen layer is hidden.
        ScreenState,
        PenInserted
        // VG-PDAScreens End
    }

    [Serializable, NetSerializable]
    public enum PdaUiKey
    {
        Key
    }

}
