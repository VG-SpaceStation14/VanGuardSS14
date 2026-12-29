// VG-Tweak Start: anatomical report
using Content.Server._VanGuard.Medicine.Anatomy;
using Content.Server._VanGuard.Medicine.Reagents;
// VG-Tweak End
using Content.Shared.Medical.HealthAnalyzer;
using Content.Shared.MedicalScanner;
using Content.Shared.Temperature.Components;

namespace Content.Server.Medical.HealthAnalyzer;

/// <inheritdoc/>
public sealed partial class ServerHealthAnalyzerSystem : HealthAnalyzerSystem
{
    [Dependency] private EntityQuery<TemperatureComponent> _temperatureQuery;

    // VG-Tweak Start: anatomical report uses the same organ model as the rest of the medicine
    [Dependency] private AnatomyStatusSystem _anatomyStatus = default!;
    // VG-Tweak End

    // VG-Tweak Start: chemical composition report for the bloodstream
    [Dependency] private BloodstreamChemicalReportSystem _chemicals = default!;
    // VG-Tweak End

    public override HealthAnalyzerUiState GetHealthAnalyzerUiState(EntityUid? target, bool scanMode)
    {
        var state = base.GetHealthAnalyzerUiState(target, scanMode);

        if (_temperatureQuery.TryComp(target, out var temp))
            state.Temperature = temp.Temperature;

        // VG-Tweak Start: anatomical report
        if (target is { } patient && _anatomyStatus.TryGetStatuses(patient, out var anatomy))
            state.Anatomy = anatomy;
        // VG-Tweak End

        // VG-Tweak Start: chemicals currently in the bloodstream
        if (target is { } chemPatient)
            state.Chemicals = _chemicals.TryBuildReport(chemPatient);
        // VG-Tweak End

        return state;
    }
}
