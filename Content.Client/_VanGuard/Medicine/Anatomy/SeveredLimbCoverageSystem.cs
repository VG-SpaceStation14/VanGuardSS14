using System.Linq;
using System.Text;
using Content.Client.Graphics;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Cuts clothing and other body overlays out of the area of a missing limb.
/// </summary>
/// <remarks>
///     Clothing is drawn as one full-body sprite layer per item, so hiding a slot would remove
///     the whole garment. Instead, the body sprite is routed through an isolated render target
///     (an identity post-shader) and invisible layers shaped exactly like the missing limbs erase
///     the pixels underneath them with <c>blend_mode none</c>. The eraser layers reuse the real
///     body part sprites, so direction, animation, species art and layer offsets all line up.
///     The eraser also writes that silhouette into the isolated stencil buffer; copies of the
///     remaining body part layers then redraw the body inside the erased area, so the small overlap
///     between the missing limb and the torso in front/back views does not punch through the body.
///     Side (east/west) facings are intentionally left untouched: the missing limb's art can sit over
///     the torso there, and masking it would cut a hole in the character or the clothing. Coverage is
///     only applied in front/back (south/north) views.
/// </remarks>
public sealed partial class SeveredLimbCoverageSystem : EntitySystem
{
    public const string EraserLayerPrefix = "VGEraser:";
    public const string RestoreLayerPrefix = "VGRestore:";
    public const string PostShaderId = "vg-body-part-mask";

    private static readonly ProtoId<ShaderPrototype> IdentityShaderId = "VGBodyPartIdentity";
    private static readonly ProtoId<ShaderPrototype> EraserShaderId = "VGBodyPartEraser";
    private static readonly ProtoId<ShaderPrototype> RestoreShaderId = "VGBodyPartRestore";

    /// <summary>
    ///     Remaining body layers that can sit behind a missing limb in some facing. They are
    ///     duplicated above the erasers, gated by the limb silhouette stencil, so the eraser only
    ///     removes clothing/overlays and never punches through the body itself.
    /// </summary>
    private static readonly HumanoidVisualLayers[] RestoreBodyLayers =
    [
        HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.Head,
        HumanoidVisualLayers.RArm,
        HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.LFoot,
        HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RHand,
    ];

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private ShaderInstance _identityShader = default!;
    private readonly Dictionary<EntityUid, CoverageState> _applied = new();

    private sealed class CoverageState
    {
        public string Signature = string.Empty;
        public readonly HashSet<string> Keys = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        _identityShader = _proto.Index(IdentityShaderId).Instance();
        SubscribeLocalEvent<MedicalAnatomyComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ClothingComponent, EquipmentVisualsUpdatedEvent>(OnEquipmentVisualsUpdated);
    }

    private void OnEquipmentVisualsUpdated(Entity<ClothingComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        if (TryComp<MedicalAnatomyComponent>(args.Equipee, out var anatomy)
            && TryComp<SpriteComponent>(args.Equipee, out var sprite)
            && anatomy.SeveredVisuals.Count > 0)
        {
            EnsureBodyCoverage(args.Equipee, anatomy, sprite);
        }
    }

    private void OnShutdown(Entity<MedicalAnatomyComponent> ent, ref ComponentShutdown args)
    {
        _applied.Remove(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<MedicalAnatomyComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var anatomy, out var sprite))
        {
            if (anatomy.SeveredVisuals.Count == 0)
            {
                if (_applied.ContainsKey(uid))
                    RemoveCoverage(uid, sprite);
                continue;
            }

            EnsureBodyCoverage(uid, anatomy, sprite);
        }
    }

    private void EnsureBodyCoverage(EntityUid uid, MedicalAnatomyComponent anatomy, SpriteComponent sprite)
    {
        if (!_applied.TryGetValue(uid, out var state))
        {
            state = new CoverageState();
            _applied[uid] = state;
        }

        // Side profiles are intentionally left untouched. The missing limb's art can overlap the
        // torso in these views, so cutting it would leave a hole in the character or the clothing.
        if (!IsFrontOrBackView(uid))
        {
            RemoveCoverageLayers(uid, sprite, state);
            state.Signature = string.Empty;
            if (_sprite.HasPostShader((uid, sprite), PostShaderId))
                _sprite.RemovePostShader((uid, sprite), PostShaderId);
            return;
        }

        var signature = BuildSignature(uid, sprite, anatomy);
        var needsRebuild = state.Signature != signature || !CoverageOnTop(uid, sprite, state);
        if (needsRebuild)
        {
            RemoveCoverageLayers(uid, sprite, state);
            AddCoverageLayers(uid, sprite, anatomy, state);
            state.Signature = signature;
        }

        if (!_sprite.HasPostShader((uid, sprite), PostShaderId))
        {
            _sprite.SetPostShader((uid, sprite), new SpriteComponent.PostShaderArgs(PostShaderId, _identityShader)
            {
                Before = ContentPostShaderIds.BeforeOutlines,
            });
        }
    }

    /// <summary>
    ///     True when the sprite is seen from the front or back; side (east/west) views are not masked.
    /// </summary>
    private bool IsFrontOrBackView(EntityUid uid)
    {
        var screenAngle = _transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation;
        var direction = screenAngle.GetCardinalDir();
        return direction is Direction.South or Direction.North;
    }

    private bool CoverageOnTop(EntityUid uid, SpriteComponent sprite, CoverageState state)
    {
        if (state.Keys.Count == 0)
            return true;

        var minIndex = int.MaxValue;
        foreach (var key in state.Keys)
        {
            if (!_sprite.LayerMapTryGet((uid, sprite), key, out var index, false))
                return false;

            minIndex = Math.Min(minIndex, index);
        }

        return minIndex == sprite.LayerData.Count - state.Keys.Count;
    }

    private void RemoveCoverage(EntityUid uid, SpriteComponent sprite)
    {
        if (!_applied.Remove(uid, out var state))
            return;

        RemoveCoverageLayers(uid, sprite, state);
        _sprite.RemovePostShader((uid, sprite), PostShaderId);
    }

    private void RemoveCoverageLayers(EntityUid uid, SpriteComponent sprite, CoverageState state)
    {
        foreach (var key in state.Keys.ToArray())
            _sprite.RemoveLayer((uid, sprite), key, logMissing: false);

        state.Keys.Clear();
    }

    private void AddCoverageLayers(EntityUid uid, SpriteComponent sprite, MedicalAnatomyComponent anatomy, CoverageState state)
    {
        AddEraserLayers(uid, sprite, anatomy, state);
        AddRestoreLayers(uid, sprite, state);
    }

    private void AddEraserLayers(EntityUid uid, SpriteComponent sprite, MedicalAnatomyComponent anatomy, CoverageState state)
    {
        foreach (var (part, data) in anatomy.SeveredVisuals.OrderBy(pair => pair.Key.Id, StringComparer.Ordinal))
        {
            var layerData = new PrototypeLayerData
            {
                Shader = EraserShaderId.Id,
                TexturePath = data.TexturePath,
                RsiPath = data.RsiPath,
                State = data.State,
                Scale = data.Scale,
                Rotation = data.Rotation,
                Offset = data.Offset,
                Visible = true,
                Color = Color.White,
                RenderingStrategy = data.RenderingStrategy,
                Cycle = data.Cycle,
                Loop = data.Loop,
            };

            var key = EraserLayerKey(part);
            var index = _sprite.AddLayer((uid, sprite), layerData, null);
            _sprite.LayerMapSet((uid, sprite), key, index);
            state.Keys.Add(key);
        }
    }

    private void AddRestoreLayers(EntityUid uid, SpriteComponent sprite, CoverageState state)
    {
        foreach (var bodyLayer in RestoreBodyLayers)
        {
            if (!_sprite.LayerMapTryGet((uid, sprite), bodyLayer, out var sourceIndex, false))
                continue;

            var source = sprite.LayerData[sourceIndex];
            if (!source.State.IsValid)
                continue;

            var rsiPath = source.RSI?.Path.ToString();
            if (rsiPath != null && rsiPath.StartsWith("/Textures/", StringComparison.Ordinal))
                rsiPath = rsiPath["/Textures/".Length..];

            var layerData = new PrototypeLayerData
            {
                Shader = RestoreShaderId.Id,
                RsiPath = rsiPath,
                State = source.State.ToString(),
                Color = source.Color,
                Scale = source.Scale,
                Rotation = source.Rotation,
                Offset = source.Offset,
                Visible = true,
                RenderingStrategy = source.RenderingStrategy,
                Cycle = source.Cycle,
                Loop = source.Loop,
            };

            var key = RestoreLayerKey(bodyLayer);
            var index = _sprite.AddLayer((uid, sprite), layerData, null);
            _sprite.LayerMapSet((uid, sprite), key, index);
            state.Keys.Add(key);
        }
    }

    private static string EraserLayerKey(ProtoId<AnatomyPartPrototype> part)
    {
        return $"{EraserLayerPrefix}{part.Id}";
    }

    private static string RestoreLayerKey(HumanoidVisualLayers layer)
    {
        return $"{RestoreLayerPrefix}{layer}";
    }

    private string BuildSignature(EntityUid uid, SpriteComponent sprite, MedicalAnatomyComponent anatomy)
    {
        var builder = new StringBuilder();
        foreach (var (part, data) in anatomy.SeveredVisuals.OrderBy(pair => pair.Key.Id, StringComparer.Ordinal))
        {
            builder.Append(part.Id).Append('|')
                .Append(data.RsiPath).Append('|')
                .Append(data.State).Append('|')
                .Append(data.TexturePath).Append('|')
                .Append(data.Offset?.X).Append(',').Append(data.Offset?.Y).Append('|')
                .Append(data.Scale?.X).Append(',').Append(data.Scale?.Y).Append('|')
                .Append(data.Rotation?.Theta).Append('|')
                .Append(data.RenderingStrategy).Append('|')
                .Append(data.Cycle).Append('|')
                .Append(data.Loop).Append('\n');
        }

        foreach (var bodyLayer in RestoreBodyLayers)
        {
            builder.Append("restore|").Append(bodyLayer).Append('|');

            if (!_sprite.LayerMapTryGet((uid, sprite), bodyLayer, out var sourceIndex, false))
            {
                builder.Append("missing\n");
                continue;
            }

            var source = sprite.LayerData[sourceIndex];
            if (!source.State.IsValid)
            {
                builder.Append("blank\n");
                continue;
            }

            builder.Append(source.State).Append('|')
                .Append(source.Color).Append('|')
                .Append(source.Scale).Append('|')
                .Append(source.Offset).Append('|')
                .Append(source.Rotation.Theta).Append('|')
                .Append(source.RenderingStrategy).Append('|')
                .Append(source.Cycle).Append('|')
                .Append(source.Loop).Append('|')
                .Append(source.RSI?.Path).Append('\n');
        }

        return builder.ToString();
    }
}
