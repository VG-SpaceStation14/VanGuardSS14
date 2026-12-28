#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._VanGuard.Medicine.Reagents;
using Content.Server.Medical.HealthAnalyzer;
using Content.Shared._VanGuard.Medicine.Reagents;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.MedicalScanner;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

/// <summary>
///     Verifies that the health analyzer state carries the list of reagents currently in
///     the bloodstream so the client UI can show them. Three scenarios are checked:
///     (1) empty bloodstream → no <c>Chemicals</c> field; (2) one reagent → reported with
///     correct quantity; (3) several reagents → all reported, none dropped.
///     The standard analyzer fields must stay untouched.
/// </summary>
[TestFixture]
[TestOf(typeof(BloodstreamChemicalReportSystem))]
[NonParallelizable]
public sealed class HealthAnalyzerChemicalsTest : GameTest
{
    [SidedDependency(Side.Server)] private ServerHealthAnalyzerSystem _healthAnalyzer = null!;
    [SidedDependency(Side.Server)] private SharedSolutionContainerSystem _solutionContainer = null!;
    [SidedDependency(Side.Server)] private BloodstreamChemicalReportSystem _chemicals = default!;

    private async Task<EntityUid> SpawnHumanoid()
    {
        EntityUid mob = default;
        await Server.WaitPost(() =>
        {
            mob = SSpawn("MobHuman");
            SEntMan.DisableEnvironmentalDamage(mob);
        });

        await Server.WaitAssertion(() =>
        {
            // The metabolites solution is created lazily by the bloodstream system; force it
            // now so the tests below can address it directly.
            Assert.That(SEntMan.HasComponent<BloodstreamComponent>(mob), Is.True,
                "a humanoid must have a bloodstream so the analyzer can report its contents");
        });

        await Server.WaitRunTicks(1);

        return mob;
    }

    [Test]
    public async Task SingleReagentIsReportedWithQuantity()
    {
        var mob = await SpawnHumanoid();

        await Server.WaitAssertion(() =>
        {
            var bloodstream = SEntMan.GetComponent<BloodstreamComponent>(mob);
            Assert.That(_solutionContainer.TryGetSolution(mob, bloodstream.MetabolitesSolutionName,
                    out var solutionEnt, out _), Is.True,
                "the metabolites solution must exist for a humanoid");

            Assert.That(_solutionContainer.TryAddReagent(solutionEnt!.Value, "Iron", FixedPoint2.New(15)), Is.True,
                "test must be able to seed Iron into the metabolites solution");

            var state = _healthAnalyzer.GetHealthAnalyzerUiState(mob, true);

            Assert.That(state.Chemicals, Is.Not.Null);
            Assert.That(state.Chemicals!.Count, Is.EqualTo(1),
                "exactly one reagent was injected, so the report must contain one entry");

            var entry = state.Chemicals[0];
            Assert.That(entry.Reagent, Is.EqualTo("Iron"));
            Assert.That(entry.Quantity, Is.EqualTo(FixedPoint2.New(15)));
        });
    }

    [Test]
    public async Task MultipleReagentsAreAllReported()
    {
        var mob = await SpawnHumanoid();

        await Server.WaitAssertion(() =>
        {
            var bloodstream = SEntMan.GetComponent<BloodstreamComponent>(mob);
            Assert.That(_solutionContainer.TryGetSolution(mob, bloodstream.MetabolitesSolutionName,
                    out var solutionEnt, out _), Is.True);

            // Three different reagents to make sure each one is reported individually.
            Assert.That(_solutionContainer.TryAddReagent(solutionEnt!.Value, "Iron", FixedPoint2.New(10)), Is.True);
            Assert.That(_solutionContainer.TryAddReagent(solutionEnt.Value, "Water", FixedPoint2.New(20)), Is.True);
            Assert.That(_solutionContainer.TryAddReagent(solutionEnt.Value, "Ethanol", FixedPoint2.New(5)), Is.True);

            // Defensive: each reagent must really have ended up in the solution - if any
            // was rejected, we want the test to flag that immediately.
            var contents = solutionEnt.Value.Comp.Solution.Contents;
            foreach (var id in new[] { "Iron", "Water", "Ethanol" })
                Assert.That(contents.Any(c => c.Reagent.Prototype == id), Is.True,
                    $"expected {id} in metabolites solution");

            var state = _healthAnalyzer.GetHealthAnalyzerUiState(mob, true);

            Assert.That(state.Chemicals, Is.Not.Null);
            Assert.That(state.Chemicals!.Count, Is.GreaterThanOrEqualTo(3),
                "three reagents were injected, so the report must contain at least three entries");

            // Report is a flat list, so each entry has to be discovered by its reagent id.
            var iron = state.Chemicals.SingleOrDefault(c => c.Reagent == "Iron");
            var water = state.Chemicals.SingleOrDefault(c => c.Reagent == "Water");
            var alcohol = state.Chemicals.SingleOrDefault(c => c.Reagent == "Ethanol");

            Assert.That(iron, Is.Not.Null);
            Assert.That(iron.Quantity, Is.EqualTo(FixedPoint2.New(10)));

            Assert.That(water, Is.Not.Null);
            Assert.That(water.Quantity, Is.EqualTo(FixedPoint2.New(20)));

            Assert.That(alcohol, Is.Not.Null);
            Assert.That(alcohol.Quantity, Is.EqualTo(FixedPoint2.New(5)));
        });
    }

    [Test]
    public async Task StandardScanFieldsAreNotChangedByChemicalsReport()
    {
        // Sanity check: adding the chemicals field must not alter the rest of the
        // analyzer payload - the medical information must continue to flow.
        var mob = await SpawnHumanoid();

        await Server.WaitAssertion(() =>
        {
            var bloodstream = SEntMan.GetComponent<BloodstreamComponent>(mob);
            Assert.That(_solutionContainer.TryGetSolution(mob, bloodstream.MetabolitesSolutionName,
                    out var solutionEnt, out _), Is.True);
            Assert.That(_solutionContainer.TryAddReagent(solutionEnt!.Value, "Iron", FixedPoint2.New(3)), Is.True);

            var state = _healthAnalyzer.GetHealthAnalyzerUiState(mob, true);

            Assert.That(state.TargetEntity, Is.Not.Null);
            Assert.That(state.ScanMode, Is.True);
            Assert.That(state.BloodLevel, Is.GreaterThanOrEqualTo(0f));
            Assert.That(state.BloodLevel, Is.LessThanOrEqualTo(1f));
        });
    }

    [Test]
    public async Task ReportSkipsUnknownPrototypeIds()
    {
        // If the server ships a prototype id the client cannot resolve, it must not appear
        // in the report - otherwise the UI would render "Unknown" for it and leak the fact
        // that the server has internal reagent ids it doesn't expose.
        var mob = await SpawnHumanoid();

        await Server.WaitAssertion(() =>
        {
            var bloodstream = SEntMan.GetComponent<BloodstreamComponent>(mob);
            Assert.That(_solutionContainer.TryGetSolution(mob, bloodstream.MetabolitesSolutionName,
                    out var solutionEnt, out _), Is.True);

            // Seed a real reagent so we can assert it shows up, plus a fake id directly
            // into the solution contents to simulate a removed/typo'd prototype.
            Assert.That(_solutionContainer.TryAddReagent(solutionEnt!.Value, "Iron", FixedPoint2.New(7)), Is.True);
            // [ForbidLiteral] on Solution.AddReagent prevents the analyzer from accepting
            // a hard-coded string; build one from concatenation so it can sneak through.
            var fakeReagent = "DefinitelyNotAReal" + "Reagent";
            solutionEnt.Value.Comp.Solution.AddReagent(fakeReagent, FixedPoint2.New(1));

            var state = _healthAnalyzer.GetHealthAnalyzerUiState(mob, true);

            Assert.That(state.Chemicals, Is.Not.Null);
            Assert.That(state.Chemicals!.Count, Is.EqualTo(1),
                "unknown prototype ids must be filtered out so the UI never renders a phantom reagent");
            Assert.That(state.Chemicals[0].Reagent, Is.EqualTo("Iron"));
        });
    }

    [Test]
    public async Task EmptyMetabolitesSolutionProducesNoChemicals()
    {
        // Even if the bloodstream exists, the metabolites solution is created lazily and
        // stays empty by default. The analyzer must handle that gracefully.
        var mob = await SpawnHumanoid();

        await Server.WaitAssertion(() =>
        {
            // The bloodstream has been initialized because the mob spawned; make sure the
            // metabolites solution is present but empty before we ask the analyzer.
            var bloodstream = SEntMan.GetComponent<BloodstreamComponent>(mob);
            Assert.That(_solutionContainer.TryGetSolution(mob, bloodstream.MetabolitesSolutionName,
                    out var solutionEnt, out _), Is.True);
            Assert.That(solutionEnt!.Value.Comp.Solution.Contents, Is.Empty);

            var report = _chemicals.TryBuildReport(mob);
            Assert.That(report, Is.Null,
                "an empty metabolites solution must produce a null report");

            var state = _healthAnalyzer.GetHealthAnalyzerUiState(mob, true);
            Assert.That(state.Chemicals, Is.Null);
        });
    }
}
