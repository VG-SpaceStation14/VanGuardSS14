using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client.Overlays;

/// <summary>
/// Fullscreen overlay that applies the night-vision shader to the rendered screen.
/// </summary>
public sealed partial class NightVisionOverlay : Overlay
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _configManager = default!;

    // VG-Tweak Start
    private static readonly ProtoId<ShaderPrototype> DefaultShader = "FutureNightVision";
    private ProtoId<ShaderPrototype> _shaderId = DefaultShader;
    private ShaderInstance _nightVisionShader;
    // VG-Tweak End

    public Color OverlayColor { get; private set; } = Color.White;
    public Color LightingColor { get; private set; } = Color.White;
    public float NoiseAmount { get; private set; }
    public float NoiseMultiplier { get; private set; }

    public bool DisableNoise = false;

    public override OverlaySpace Space => OverlaySpace.BeforeLighting | OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public NightVisionOverlay()
    {
        IoCManager.InjectDependencies(this);
        // VG-Tweak Start
        _nightVisionShader = _prototypeManager.Index(DefaultShader).InstanceUnique();
        // VG-Tweak End
        _configManager.OnValueChanged(CCVars.DisableNightVisionNoise, OnNightVisionNoiseChanged, invokeImmediately: true);
    }

    private void OnNightVisionNoiseChanged(bool toggle)
    {
        DisableNoise = toggle;
    }

    // VG-Tweak Start
    public void SetShader(string shader)
    {
        var id = new ProtoId<ShaderPrototype>(shader);
        if (id == _shaderId)
            return;

        _shaderId = id;
        _nightVisionShader = _prototypeManager.Index(id).InstanceUnique();
    }
    // VG-Tweak End

    public void SetParameters(Color overlayColor, Color lightingColor, float noiseAmount, float noiseMultiplier)
    {
        OverlayColor = overlayColor;
        LightingColor = lightingColor;
        NoiseAmount = noiseAmount;
        NoiseMultiplier = noiseMultiplier;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var handle = args.WorldHandle;
        var isSpace = args.Space == OverlaySpace.WorldSpace;

        if (isSpace)
        {
            _nightVisionShader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            // VG-Tweak Start
            // VanGuard uses clean future optics shaders without tube noise.
            // VG-Tweak End
            handle.UseShader(_nightVisionShader);
        }

        var drawingColor = isSpace ? OverlayColor : LightingColor;
        handle.DrawRect(args.WorldBounds, drawingColor);
    }
}
