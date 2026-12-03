#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.CCVars;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Administration;

/// <summary>
/// Regression test for the new-player alert sound in <see cref="Content.Server.GameTicking.ServerGameTicker"/>.
/// </summary>
/// <remarks>
/// Connecting a client used to unconditionally play an alert sound to the admins, which spawns a
/// server-side audio entity that outlives the client join. In integration tests the client connects
/// during pair setup, so that entity was still alive when the test body ran and any test asserting
/// an initially empty server (e.g. <c>SaveLoadSaveTest</c>) failed on the leftover entity.
/// The sound must therefore only play when it is explicitly enabled.
/// </remarks>
[TestFixture]
public sealed class NewPlayerJoinSoundTest : GameTest
{
    [Test]
    [Description("Connecting a client must not spawn lingering server entities while the alert sound is disabled.")]
    public async Task AlertSoundDisabledByDefaultAndSpawnsNothing()
    {
        // The alert sound spawns a transient audio entity, so it is opt-in and must stay off by default.
        Assume.That(Server.CfgMan.GetCVar(VGCCVars.NewPlayerJoinSound), Is.False,
            "This test only applies to the default (disabled) alert sound");

        // The pair is created with an already connected client, so the join handshake has run.
        // Tick a bit so that any deferred (timer-based) alert sound would have fired by now.
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var audioEntities = new List<EntityUid>();
            var audio = SEntMan.EntityQueryEnumerator<AudioComponent>();
            while (audio.MoveNext(out var uid, out _))
            {
                audioEntities.Add(uid);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(audioEntities, Is.Empty,
                    $"Connecting a client spawned audio entities: {string.Join(", ", audioEntities.Select(ent => SToPrettyString(ent)))}");
                Assert.That(SEntMan.EntityCount, Is.Zero,
                    $"Connecting a client spawned lingering entities: {string.Join(", ", SEntMan.GetEntities().Select(ent => SToPrettyString(ent)))}");
            }
        });
    }
}
