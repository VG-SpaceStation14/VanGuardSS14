using System;
using System.Security.Cryptography;

namespace Content.Server._VanGuard.VoiceProfiles;

public static class VoiceProfileIdGenerator
{
    public const string ProfilePrefix = "vp_";
    public const string PersonalPrefix = "pv_";

    public static string NewProfileId() => ProfilePrefix + NewRandomPart();
    public static string NewPersonalId() => PersonalPrefix + NewRandomPart();

    private static string NewRandomPart()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }
}
