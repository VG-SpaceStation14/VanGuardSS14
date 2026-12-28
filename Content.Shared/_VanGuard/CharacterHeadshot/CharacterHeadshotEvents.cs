using System;
using Robust.Shared.Serialization;

namespace Content.Shared._VanGuard.CharacterHeadshot;

[Serializable, NetSerializable]
public enum CharacterHeadshotError : byte
{
    None = 0,
    Disabled = 1,
    InvalidUrl = 2,
    HostNotAllowed = 3,
    FetchFailed = 4,
    InvalidImage = 5,
    TooLarge = 6,
    RateLimited = 7,
}

[Serializable, NetSerializable]
public sealed class HeadshotPreviewRequestEvent : EntityEventArgs
{
    public uint RequestId;
    public string Url = string.Empty;

    public HeadshotPreviewRequestEvent()
    {
    }

    public HeadshotPreviewRequestEvent(uint requestId, string url)
    {
        RequestId = requestId;
        Url = url;
    }
}

[Serializable, NetSerializable]
public sealed class HeadshotPreviewResponseEvent : EntityEventArgs
{
    public uint RequestId;
    public bool Success;
    public byte[] Image = Array.Empty<byte>();
    public CharacterHeadshotError Error;

    public HeadshotPreviewResponseEvent()
    {
    }

    public HeadshotPreviewResponseEvent(uint requestId, byte[]? image, CharacterHeadshotError error)
    {
        RequestId = requestId;
        Success = image != null;
        Image = image ?? Array.Empty<byte>();
        Error = error;
    }
}

[Serializable, NetSerializable]
public sealed class CharacterHeadshotRequestEvent : EntityEventArgs
{
    public NetEntity Target;
    public uint RequestId;

    public CharacterHeadshotRequestEvent()
    {
    }

    public CharacterHeadshotRequestEvent(NetEntity target, uint requestId)
    {
        Target = target;
        RequestId = requestId;
    }
}

[Serializable, NetSerializable]
public sealed class CharacterHeadshotResponseEvent : EntityEventArgs
{
    public NetEntity Target;
    public uint RequestId;
    public bool Success;
    public string Name = string.Empty;
    public string Description = string.Empty;
    public byte[] Image = Array.Empty<byte>();

    public CharacterHeadshotResponseEvent()
    {
    }

    public CharacterHeadshotResponseEvent(
        NetEntity target,
        uint requestId,
        bool success,
        string name,
        string description,
        byte[]? image)
    {
        Target = target;
        RequestId = requestId;
        Success = success;
        Name = name;
        Description = description;
        Image = image ?? Array.Empty<byte>();
    }
}
