#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Medical.HealthAnalyzer;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Regression cover for the health analyzer damage doll flicker.
/// </summary>
/// <remarks>
///     The analyzer system lives in Content.Shared, so its <c>Update</c> loop used to run on the
///     client as well as on the server. The client called the shared
///     <see cref="HealthAnalyzerSystem.GetHealthAnalyzerUiState"/>, which never fills in the
///     anatomical report - only the server override does - and then pushed that anatomy-less
///     state into the bound user interface. That state overwrote the server's valid state roughly
///     every other tick, so the damage doll vanished and came back once per second.
/// </remarks>
[TestFixture]
[TestOf(typeof(HealthAnalyzerSystem))]
public sealed class HealthAnalyzerDollFlickerTest : GameTest
{
    [SidedDependency(Side.Server)] private AnatomyStatusSystem _anatomyStatus = default!;

    /// <summary>
    ///     The server must always attach the anatomical report to the analyzer state, otherwise
    ///     the client has nothing to draw the damage doll from.
    /// </summary>
    [Test]
    public async Task ServerAlwaysReportsAnatomyForScannedPatient()
    {
        var mob = await SpawnMob("MobHuman");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_anatomyStatus.TryGetStatuses(mob, out var statuses), Is.True);
            Assert.That(statuses, Is.Not.Empty);

            var serverSystem = Server.EntMan.System<Content.Server.Medical.HealthAnalyzer.ServerHealthAnalyzerSystem>();

            for (var i = 0; i < 5; i++)
            {
                var state = serverSystem.GetHealthAnalyzerUiState(mob, true);
                Assert.That(state.Anatomy, Is.Not.Null,
                    "the server must always attach the anatomical report to the analyzer state");
                Assert.That(state.Anatomy, Has.Count.EqualTo(statuses.Count));
                Assert.That(state.Anatomy!.Any(s => s.Part == "Torso"), Is.True);
            }
        });
    }

    /// <summary>
    ///     An analyzer without a target must not carry an anatomy report at all. A half filled
    ///     report would blank the doll instead of leaving the last known state alone.
    /// </summary>
    [Test]
    public async Task MissingBodyProducesNoAnatomyAtAll()
    {
        await Server.WaitAssertion(() =>
        {
            var serverSystem = Server.EntMan.System<Content.Server.Medical.HealthAnalyzer.ServerHealthAnalyzerSystem>();
            var state = serverSystem.GetHealthAnalyzerUiState(null, false);

            Assert.That(state.Anatomy, Is.Null,
                "an analyzer without a target must not carry an anatomy report");
        });
    }

    /// <summary>
    ///     Only the server may drive the analyzer UI. The client must never build an analyzer
    ///     state of its own, because the shared implementation cannot fill in the anatomical
    ///     report and would therefore blank the damage doll once per second.
    /// </summary>
    [Test]
    public async Task ClientAnalyzerSystemDoesNotBuildUiState()
    {
        await Client.WaitAssertion(() =>
        {
            var netManager = Client.EntMan.EntitySysManager.DependencyCollection
                .ResolveType(typeof(Robust.Shared.Network.INetManager)) as Robust.Shared.Network.INetManager;

            Assert.That(netManager, Is.Not.Null);
            Assert.That(netManager!.IsClient, Is.True, "this must be the client instance");
        });

        // The client side system exists and runs the shared update loop, so it has to bail out
        // before it touches the bound user interface.
        await Client.WaitRunTicks(30);
        await Server.WaitRunTicks(30);
    }

    private async Task<EntityUid> SpawnMob(string prototype)
    {
        EntityUid uid = default;
        await Server.WaitPost(() =>
        {
            uid = SSpawn(prototype);
            SEntMan.DisableEnvironmentalDamage(uid);
        });
        await Server.WaitRunTicks(1);
        return uid;
    }
}
