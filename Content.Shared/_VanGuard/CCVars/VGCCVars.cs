using Robust.Shared.Configuration;

namespace Content.Shared._VanGuard.CCVars;

[CVarDefs]
public sealed class VGCCVars
{
    /// <summary>
    ///     Detailed_Examine enable
    /// </summary>
    public static readonly CVarDef<bool> DetailedExamine =
        CVarDef.Create("vg.detailed_examine", true, CVar.CLIENT | CVar.ARCHIVE);

    /// <summary>
    ///     Discord ban webhook link
    /// </summary>
    public static readonly CVarDef<string> DiscordBanWebhook =
        CVarDef.Create("vg.discord.ban_webhook", string.Empty, CVar.SERVERONLY);

    /// <summary>
    ///     Discord ban webhook enable
    /// </summary>
    public static readonly CVarDef<bool> DiscordBanWebhookEnabled =
        CVarDef.Create("vg.discord.ban_webhook_enabled", true, CVar.SERVERONLY);

    // Light bloom
    /// <summary>
    ///     Bloom (glow) effect enable. When disabled, no glow/bloom effect is rendered.
    /// </summary>
    public static readonly CVarDef<bool> BloomEnabled =
        CVarDef.Create("vg.bloom_enabled", true, CVar.CLIENT | CVar.ARCHIVE);

    /// <summary>
    ///     Enable the cone-shaped light glow (flashlights).
    /// </summary>
    public static readonly CVarDef<bool> LightBloomConeEnable =
        CVarDef.Create("vg.light_bloom_cone_enable", false, CVar.CLIENT | CVar.ARCHIVE);

    /// <summary>
    ///     Strength of the light bloom glow.
    /// </summary>
    public static readonly CVarDef<float> LightBloomStrength =
        CVarDef.Create("vg.light_bloom_strength", 0.1f, CVar.CLIENT | CVar.ARCHIVE);

    /// <summary>
    ///     Strength of the volumetric light glow.
    /// </summary>
    public static readonly CVarDef<float> VolumetricLightStrength =
        CVarDef.Create("vg.volumetric_light_strength", 0.001f, CVar.CLIENT | CVar.ARCHIVE);

    /// <summary>
    ///     Should the client render inline sprites (icons) in pointing chat messages?
    /// </summary>
    public static readonly CVarDef<bool> PointingChatSprites =
        CVarDef.Create("vg.pointing_chat_sprites", true, CVar.CLIENT | CVar.ARCHIVE);

    /// <summary>
    ///     Enables the automatic round-start Lavaland bootstrap. Disabled by default
    ///     for lightweight/test servers; VanGuard's common config enables it.
    /// </summary>
    public static readonly CVarDef<bool> LavalandRoundstart =
        CVarDef.Create("vg.lavaland_roundstart", false, CVar.SERVERONLY);

    /*
     * Administration
     */

    /// <summary>
    ///     Should the server play an alert sound to the admins whenever a new player connects?
    ///     Disabled by default so that headless/test servers don't spawn audio entities on
    ///     every client connection (VanGuard's common config enables it).
    /// </summary>
    public static readonly CVarDef<bool> NewPlayerJoinSound =
        CVarDef.Create("vg.admin.new_player_join_sound", false, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Secret token for communication with the Python bot.
    /// </summary>
    public static readonly CVarDef<string> DiscordBotSecret =
        CVarDef.Create("vg.discord.bot_secret", "CHANGE_THIS_TO_A_RANDOM_SECRET_STRING", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /*
     * Late arrivals shuttle
     */

    /// <summary>
    ///     Enables the VanGuard late-arrivals shuttle and disables the upstream rolling arrivals shuttle.
    ///     A restart is required when changing this.
    /// </summary>
    public static readonly CVarDef<bool> ArrivalsEnabled =
        CVarDef.Create("vg.arrivals.enabled", true, CVar.SERVERONLY);

    /// <summary>
    ///     Grid map used for every station's late-arrivals shuttle.
    /// </summary>
    public static readonly CVarDef<string> ArrivalsShuttlePath =
        CVarDef.Create("vg.arrivals.shuttle_path", "/Maps/_VanGuard/Shuttles/NT - Arrivals.yml", CVar.SERVERONLY);

    /// <summary>
    ///     FTL startup time before the arrivals shuttle leaves the bluespace staging area or the station.
    /// </summary>
    public static readonly CVarDef<float> ArrivalsStartupTime =
        CVarDef.Create("vg.arrivals.startup_time", 3f, CVar.SERVERONLY);

    /// <summary>
    ///     FTL travel time from the staging area to the station.
    /// </summary>
    public static readonly CVarDef<float> ArrivalsTravelTime =
        CVarDef.Create("vg.arrivals.travel_time", 12f, CVar.SERVERONLY);

    /// <summary>
    ///     How long a docked and empty arrivals shuttle waits before departing.
    /// </summary>
    public static readonly CVarDef<float> ArrivalsDepartureDelay =
        CVarDef.Create("vg.arrivals.departure_delay", 15f, CVar.SERVERONLY);

    /// <summary>
    ///     Maximum time the arrivals shuttle may stay docked. After this, passengers are safely evacuated.
    /// </summary>
    public static readonly CVarDef<float> ArrivalsMaxDockTime =
        CVarDef.Create("vg.arrivals.max_dock_time", 45f, CVar.SERVERONLY);

    /// <summary>
    ///     Maximum time the arrivals shuttle may spend trying to reach and dock with its station.
    ///     If it cannot dock, passengers are evacuated and the shuttle is returned to bluespace.
    /// </summary>
    public static readonly CVarDef<float> ArrivalsMaxFlightTime =
        CVarDef.Create("vg.arrivals.max_flight_time", 90f, CVar.SERVERONLY);

    /// <summary>
    ///     Delay between failed attempts to dock with an occupied arrivals dock.
    /// </summary>
    public static readonly CVarDef<float> ArrivalsDockRetryInterval =
        CVarDef.Create("vg.arrivals.dock_retry_interval", 5f, CVar.SERVERONLY);

    /// <summary>
    ///     FTL travel time when the arrivals shuttle returns to the bluespace staging area.
    /// </summary>
    public static readonly CVarDef<float> ArrivalsReturnTime =
        CVarDef.Create("vg.arrivals.return_time", 5f, CVar.SERVERONLY);

    /*
     * Mob critical state phases
     */

    /// <summary>
    ///     Seconds a mob stays conscious in softcrit before entering hardcrit.
    ///     Zero applies hardcrit on the next tick.
    /// </summary>
    public static readonly CVarDef<float> MobStateSoftcritHardcritDelay =
        CVarDef.Create("vg.mobstate.softcrit_hardcrit_delay", 10f, CVar.SERVER);

    /// <summary>
    ///     Speed multiplier applied on top of normal crawling speed while in softcrit.
    /// </summary>
    public static readonly CVarDef<float> MobStateSoftcritCrawlMultiplier =
        CVarDef.Create("vg.mobstate.softcrit_crawl_multiplier", 0.5f, CVar.SERVER);

    /*
     * Character headshots
     */

    /// <summary>
    ///     Enables the character headshot field and headshot card.
    /// </summary>
    public static readonly CVarDef<bool> CharacterHeadshotEnabled =
        CVarDef.Create("vg.character.headshot_enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     Comma-separated exact hosts from which headshots may be loaded.
    /// </summary>
    public static readonly CVarDef<string> CharacterHeadshotAllowedHosts =
        CVarDef.Create("vg.character.headshot_allowed_hosts", "i.pinimg.com", CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     Rate limit period for headshot preview and card requests.
    /// </summary>
    public static readonly CVarDef<float> CharacterHeadshotRateLimitPeriod =
        CVarDef.Create("vg.character.headshot_rate_limit_period", 5f, CVar.SERVERONLY);

    /// <summary>
    ///     Number of headshot preview and card requests allowed per rate limit period.
    /// </summary>
    public static readonly CVarDef<int> CharacterHeadshotRateLimitCount =
        CVarDef.Create("vg.character.headshot_rate_limit_count", 10, CVar.SERVERONLY);
}
