using System.Linq;
using System.Text;
using Content.Client.Graphics;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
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
/// </remarks>
public sealed partial class SeveredLimbCoverageSystem : EntitySystem
{
    public const string EraserLayerPrefix = "VGEraser:";
    public const string PostShaderId = "vg-body-part-mask";

    private static readonly ProtoId<ShaderPrototype> IdentityShaderId = "VGBodyPartIdentity";
    private static readonly ProtoId<ShaderPrototype> EraserShaderId = "VGBodyPartEraser";

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _proto = default!;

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
        var signature = BuildSignature(anatomy);
        if (!_applied.TryGetValue(uid, out var state))
        {
            state = new CoverageState();
            _applied[uid] = state;
        }

        var needsRebuild = state.Signature != signature || !ErasersOnTop(uid, sprite, anatomy, state);
        if (needsRebuild)
        {
            RemoveEraserLayers(uid, sprite, state);
            AddEraserLayers(uid, sprite, anatomy, state);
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

    private bool ErasersOnTop(EntityUid uid, SpriteComponent sprite, MedicalAnatomyComponent anatomy, CoverageState state)
    {
        if (state.Keys.Count != anatomy.SeveredVisuals.Count)
            return false;

        var minIndex = int.MaxValue;
        foreach (var part in anatomy.SeveredVisuals.Keys)
        {
            var key = EraserLayerKey(part);
            if (!state.Keys.Contains(key) || !_sprite.LayerMapTryGet((uid, sprite), key, out var index, false))
                return false;

            minIndex = Math.Min(minIndex, index);
        }

        return anatomy.SeveredVisuals.Count > 0 && minIndex == sprite.LayerData.Count - anatomy.SeveredVisuals.Count;
    }

    private void RemoveCoverage(EntityUid uid, SpriteComponent sprite)
    {
        if (!_applied.Remove(uid, out var state))
            return;

        RemoveEraserLayers(uid, sprite, state);
        _sprite.RemovePostShader((uid, sprite), PostShaderId);
    }

    private void RemoveEraserLayers(EntityUid uid, SpriteComponent sprite, CoverageState state)
    {
        foreach (var key in state.Keys.ToArray())
            _sprite.RemoveLayer((uid, sprite), key, logMissing: false);

        state.Keys.Clear();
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

    private static string EraserLayerKey(ProtoId<AnatomyPartPrototype> part)
    {
        return $"{EraserLayerPrefix}{part.Id}";
    }

    private static string BuildSignature(MedicalAnatomyComponent anatomy)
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

        return builder.ToString();
    }
}
