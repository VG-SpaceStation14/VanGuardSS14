using Content.Shared._VanGuard.Medicine.Reagents;
using Content.Shared.Body.Components;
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
    ///     Read the metabolites solution from the bloodstream of <paramref name="patient"/>
    ///     and return a list of reagents with non-zero amount.
    ///     Returns <c>null</c> when the patient has no bloodstream, the solution is missing,
    ///     or the solution is empty so the UI can suppress the section.
    /// </summary>
    public List<ReagentStatus>? TryBuildReport(EntityUid patient)
    {
        if (!TryComp<BloodstreamComponent>(patient, out var bloodstream))
            return null;

        if (!_solutionContainer.ResolveSolution(patient,
                bloodstream.MetabolitesSolutionName,
                ref bloodstream.MetabolitesSolution,
                out var solution))
            return null;

        if (solution is not { } sol || sol.Contents.Count == 0)
            return null;

        var report = new List<ReagentStatus>(sol.Contents.Count);

        foreach (var reagent in sol.Contents)
        {
            if (reagent.Quantity <= FixedPoint2.Zero)
                continue;

            // Only ship prototype ids that the client can resolve. A typo or a removed
            // prototype should not leak an unknown reagent into the report.
            var protoId = new ProtoId<ReagentPrototype>(reagent.Reagent.Prototype);
            if (!_prototypes.HasIndex(protoId))
                continue;

            report.Add(new ReagentStatus(protoId.Id, reagent.Quantity));
        }

        return report.Count == 0 ? null : report;
    }
}
