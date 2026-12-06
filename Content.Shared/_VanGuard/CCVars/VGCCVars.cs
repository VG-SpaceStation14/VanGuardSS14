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
    ///     Time (in seconds) a mob stays in the conscious softcrit phase
    ///     after entering <see cref="Content.Shared.Mobs.MobState.Critical"/>
    ///     before the unconscious hardcrit phase is applied.
    ///     0 means the mob enters hardcrit immediately on crit. Default 10
    ///     keeps the mob in the conscious phase long enough for players to
    ///     notice their state and reposition via crawl.
    /// </summary>
    public static readonly CVarDef<float> MobStateSoftcritHardcritDelay =
        CVarDef.Create("mobstate.softcrit_hardcrit_delay", 10f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     Speed multiplier applied to a mob in softcrit phase relative to
    ///     its normal crawling speed. Softcrit crawling is intentionally
    ///     slower than ordinary crawling: 1.0 = same as normal crawling,
    ///     0.5 = twice slower, etc. The default 0.5 was chosen after play
    ///     testing: SS13 (BandaStation) produces a roughly 3-3.5x slowdown
    ///     for softcrit relative to walking, and VanGuard's normal crawl
    ///     is already 0.4x of walking, so 0.5 of crawl (~20% of walking)
    ///     matches that perceived pace while staying noticeably slower than
    ///     ordinary crawl.
    /// </summary>
    public static readonly CVarDef<float> MobStateSoftcritCrawlMultiplier =
        CVarDef.Create("mobstate.softcrit_crawl_multiplier", 0.5f, CVar.SERVER | CVar.REPLICATED);
}
