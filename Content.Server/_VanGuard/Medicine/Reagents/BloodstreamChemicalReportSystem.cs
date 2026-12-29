using Content.Shared._VanGuard.Medicine.Reagents;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Medicine.Reagents;

/// <summary>
///     Builds the chemical composition report that the health analyzer sends to its
///     client UI. Lives outside <see cref="Content.Server.Medical.HealthAnalyzer.ServerHealthAnalyzerSystem"/>
///     so the analyzer itself keeps no clinical chemistry dependencies and the report
///     stays the single source of truth for "what's in the bloodstream right now".
/// </summary>
public sealed partial class BloodstreamChemicalReportSystem : EntitySystem
{
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>
    ///     Read every chemical the patient has absorbed. Combines the
    ///     <c>bloodstream</c> solution (where recently injected drugs live) with the
    ///     <c>metabolites</c> solution (where drugs without explicit metabolism rules
    ///     end up). Both solutions are part of the bloodstream and contain "things
    ///     currently inside the body", so the analyzer reports both.
    ///
    ///     Returns <c>null</c> when the patient has no bloodstream or the combined
    ///     contents are empty so the UI can suppress the section.
    /// </summary>
    public List<ReagentStatus>? TryBuildReport(EntityUid patient)
    {
        if (!TryComp<BloodstreamComponent>(patient, out var bloodstream))
            return null;

        // Aggregating by reagent prototype id keeps the report one line per chemical
        // even when the same drug is split across the two solutions. Quantities above
        // the bloodstream's baseline composition are reported so the medic sees only
        // what's actually different from a healthy patient.
        var totals = new Dictionary<string, FixedPoint2>();
        var baseline = new Dictionary<string, FixedPoint2>();
        foreach (var entry in bloodstream.BloodReferenceSolution.Contents)
            baseline[entry.Reagent.Prototype] = entry.Quantity;

        Accumulate(patient, bloodstream, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, totals);
        Accumulate(patient, bloodstream, bloodstream.MetabolitesSolutionName, ref bloodstream.MetabolitesSolution, totals);

        foreach (var (id, baseQty) in baseline)
        {
            var current = totals.GetValueOrDefault(id);
            if (current <= baseQty)
                totals.Remove(id);
            else
                totals[id] = current - baseQty;
        }

        if (totals.Count == 0)
            return null;

        var report = new List<ReagentStatus>(totals.Count);
        foreach (var (id, quantity) in totals)
        {
            if (quantity <= FixedPoint2.Zero)
                continue;

            // Only ship prototype ids that the client can resolve. A typo or a removed
            // prototype should not leak an unknown reagent into the report.
            if (!_prototypes.HasIndex<ReagentPrototype>(new ProtoId<ReagentPrototype>(id)))
                continue;

            report.Add(new ReagentStatus(id, quantity));
        }

        return report.Count == 0 ? null : report;
    }

    /// <summary>
    ///     Pull a single solution from the bloodstream and fold its contents into
    ///     <paramref name="totals"/>. Missing or empty solutions are silently skipped
    ///     because the analyzer must work for patients whose bloodstream has only
    ///     one of the two pools populated.
    /// </summary>
    private void Accumulate(
        EntityUid patient,
        BloodstreamComponent bloodstream,
        string solutionName,
        ref Entity<SolutionComponent>? cached,
        Dictionary<string, FixedPoint2> totals)
    {
        if (!_solutionContainer.ResolveSolution(patient,
                solutionName,
                ref cached,
                out var solution))
            return;

        if (solution is not { } sol)
            return;

        foreach (var reagent in sol.Contents)
        {
            if (reagent.Quantity <= FixedPoint2.Zero)
                continue;

            totals[reagent.Reagent.Prototype] =
                totals.GetValueOrDefault(reagent.Reagent.Prototype) + reagent.Quantity;
        }
    }
}
