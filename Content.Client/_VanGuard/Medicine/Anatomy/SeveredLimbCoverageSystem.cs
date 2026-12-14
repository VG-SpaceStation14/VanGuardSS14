using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Content.Client.Graphics;
using Content.Client.Inventory;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Tag;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Cuts selected clothing out of the area of a missing limb.
/// </summary>
/// <remarks>
///     Clothing is drawn as one full-body sprite layer per item, so hiding a slot would remove
///     the whole garment. Instead, the body sprite is routed through an isolated render target
///     (an identity post-shader) and invisible layers shaped exactly like the missing limbs erase
///     the pixels underneath them with <c>blend_mode none</c>. The eraser layers reuse the real
///     body part sprites, so direction, animation, species art and layer offsets all line up.
///     The eraser also writes that silhouette into the isolated stencil buffer; non-target layers
///     below it are duplicated immediately above it and gated by that stencil, so they are never
///     punched through. Only jumpsuits, jacket/coat outerwear, gloves and shoes are targeted;
///     neckwear, backwear, headwear, armor, pressure suits and all other layers remain intact.
///     Side (east/west) facings are intentionally left untouched.
/// </remarks>
public sealed partial class SeveredLimbCoverageSystem : EntitySystem
{
    public const string EraserLayerPrefix = "VGEraser:";
    public const string RestoreLayerPrefix = "VGRestore:";
    public const string PostShaderId = "vg-body-part-mask";

    private static readonly ProtoId<ShaderPrototype> IdentityShaderId = "VGBodyPartIdentity";
    private static readonly ProtoId<ShaderPrototype> EraserShaderId = "VGBodyPartEraser";
    private static readonly ProtoId<ShaderPrototype> RestoreShaderId = "VGBodyPartRestore";

    private static readonly string[] TargetSlots = ["jumpsuit", "outerClothing", "gloves", "shoes"];

    private static readonly string[] CuttableOuterBases =
    [
        "ClothingOuterJacketBase",
        "ClothingOuterStorageFoldableBase",
        "ClothingOuterStorageBase",
    ];

    private static readonly string[] PressureOuterBases =
    [
        "ClothingOuterEVASuitBase",
        "ClothingOuterHardsuitBase",
    ];

    private static readonly string[] DamageOverlayZones = ["Chest", "Head", "LArm", "RArm", "LLeg", "RLeg"];

    private static readonly ProtoId<TagPrototype> ApronTag = "Apron";
    private static readonly ProtoId<TagPrototype> HiVizTag = "HiViz";

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private TagSystem _tag = default!;

    private ShaderInstance _identityShader = default!;
    private readonly Dictionary<EntityUid, CoverageState> _applied = new();

    private sealed class CoverageState
    {
        public string Signature = string.Empty;
        public readonly HashSet<string> Keys = new();
    }

    private sealed class CoveragePlan
    {
        public readonly HashSet<int> TargetIndices = new();
        public readonly StringBuilder Decisions = new();
        public readonly Dictionary<int, string> KnownKeys = new();
        public int InsertIndex;

        public bool HasTargets => TargetIndices.Count > 0;
    }

    private readonly record struct RestoreSource(int Index, string Key, SpriteComponent.Layer Source);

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
            RemovePostShader(uid, sprite);
            return;
        }

        var plan = BuildPlan(uid, sprite);
        if (!plan.HasTargets)
        {
            RemoveCoverageLayers(uid, sprite, state);
            state.Signature = string.Empty;
            RemovePostShader(uid, sprite);
            return;
        }

        var signature = BuildSignature(uid, sprite, anatomy, plan, state);
        if (state.Signature != signature || !CoverageLayersExist(uid, sprite, state))
        {
            RemoveCoverageLayers(uid, sprite, state);
            AddCoverageLayers(uid, sprite, anatomy, plan, state);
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

    private void RemovePostShader(EntityUid uid, SpriteComponent sprite)
    {
        if (_sprite.HasPostShader((uid, sprite), PostShaderId))
            _sprite.RemovePostShader((uid, sprite), PostShaderId);
    }

    private void RemoveCoverage(EntityUid uid, SpriteComponent sprite)
    {
        if (!_applied.Remove(uid, out var state))
            return;

        RemoveCoverageLayers(uid, sprite, state);
        RemovePostShader(uid, sprite);
    }

    private void RemoveCoverageLayers(EntityUid uid, SpriteComponent sprite, CoverageState state)
    {
        foreach (var key in state.Keys.ToArray())
            _sprite.RemoveLayer((uid, sprite), key, logMissing: false);

        state.Keys.Clear();
    }

    private bool CoverageLayersExist(EntityUid uid, SpriteComponent sprite, CoverageState state)
    {
        if (state.Keys.Count == 0)
            return false;

        foreach (var key in state.Keys)
        {
            if (!_sprite.LayerMapTryGet((uid, sprite), key, out _, false))
                return false;
        }

        return true;
    }

    private CoveragePlan BuildPlan(EntityUid uid, SpriteComponent sprite)
    {
        var plan = new CoveragePlan();

        if (!TryComp<InventorySlotsComponent>(uid, out var slots)
            || !TryComp<InventoryComponent>(uid, out var inventory))
            return plan;

        foreach (var slot in TargetSlots)
        {
            if (!_inventory.TryGetSlotEntity(uid, slot, out var item, inventory) || item is not { } itemUid)
            {
                plan.Decisions.Append(slot).Append("|none\n");
                continue;
            }

            var cut = ShouldCutSlot(itemUid, slot);
            var protoId = MetaData(itemUid).EntityPrototype?.ID ?? "?";
            plan.Decisions.Append(slot).Append('|').Append(protoId).Append('|').Append(cut ? '1' : '0').Append('\n');

            if (!cut || !slots.VisualLayerKeys.TryGetValue(slot, out var keys))
                continue;

            foreach (var key in keys)
            {
                if (_sprite.LayerMapTryGet((uid, sprite), key, out var index, false))
                    plan.TargetIndices.Add(index);
            }
        }

        if (plan.TargetIndices.Count > 0)
            plan.InsertIndex = plan.TargetIndices.Max() + 1;

        CollectKnownKeys(uid, sprite, slots, plan.KnownKeys);
        return plan;
    }

    private bool ShouldCutSlot(EntityUid item, string slot)
    {
        if (slot == "outerClothing")
            return IsCuttableOuter(item);

        return slot is "jumpsuit" or "gloves" or "shoes";
    }

    /// <summary>
    ///     Only sleeved jackets/coats are cut. Pressure suits, capes/aprons and other outer pieces
    ///     whose silhouette must remain whole are preserved.
    /// </summary>
    private bool IsCuttableOuter(EntityUid item)
    {
        if (HasAncestor(item, PressureOuterBases))
            return false;

        if (_tag.HasTag(item, ApronTag) || _tag.HasTag(item, HiVizTag))
            return false;

        return HasAncestor(item, CuttableOuterBases);
    }

    private bool HasAncestor(EntityUid item, string[] ancestors)
    {
        var meta = MetaData(item);
        if (meta.EntityPrototype is not { } proto)
            return false;

        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (ancestors.Contains(id))
                return true;
        }

        return false;
    }

    private void CollectKnownKeys(EntityUid uid, SpriteComponent sprite, InventorySlotsComponent slots,
        Dictionary<int, string> result)
    {
        void AddString(string key)
        {
            if (_sprite.LayerMapTryGet((uid, sprite), key, out var index, false) && !result.ContainsKey(index))
                result[index] = key;
        }

        void AddEnum(Enum key)
        {
            if (_sprite.LayerMapTryGet((uid, sprite), key, out var index, false) && !result.ContainsKey(index))
                result[index] = key.ToString() ?? string.Empty;
        }

        foreach (var layer in Enum.GetValues<HumanoidVisualLayers>())
            AddEnum(layer);

        foreach (var (slot, keys) in slots.VisualLayerKeys)
        {
            AddString(slot);
            foreach (var key in keys)
                AddString(key);
        }

        foreach (var zone in DamageOverlayZones)
        {
            AddString($"{zone}Brute");
            AddString($"{zone}Burn");
            AddString($"VG{zone}Brute");
            AddString($"VG{zone}Burn");
        }
    }

    private void AddCoverageLayers(EntityUid uid, SpriteComponent sprite, MedicalAnatomyComponent anatomy,
        CoveragePlan plan, CoverageState state)
    {
        var restoreSources = new List<RestoreSource>();
        for (var i = 0; i < plan.InsertIndex && i < sprite.LayerData.Count; i++)
        {
            if (plan.TargetIndices.Contains(i))
                continue;

            var source = sprite.LayerData[i];
            if (!IsRestorable(source))
                continue;

            var knownKey = plan.KnownKeys.GetValueOrDefault(i) ?? $"i{i}";
            restoreSources.Add(new RestoreSource(i, knownKey, source));
        }

        var index = plan.InsertIndex;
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
            var added = _sprite.AddLayer((uid, sprite), layerData, index++);
            _sprite.LayerMapSet((uid, sprite), key, added);
            state.Keys.Add(key);
        }

        foreach (var restore in restoreSources)
        {
            var key = $"{RestoreLayerPrefix}{restore.Key}";
            if (state.Keys.Contains(key))
                key = $"{RestoreLayerPrefix}{restore.Key}:{restore.Index}";

            var added = AddRestoreLayer(uid, sprite, restore.Source, index++);
            _sprite.LayerMapSet((uid, sprite), key, added);
            state.Keys.Add(key);
        }
    }

    private static bool IsRestorable(SpriteComponent.Layer layer)
    {
        if (layer.Blank || !layer.Visible || layer.CopyToShaderParameters != null)
            return false;

        if (layer.State.IsValid && layer.ActualRsi != null)
            return true;

        return layer.Texture != null;
    }

    private int AddRestoreLayer(EntityUid uid, SpriteComponent sprite, SpriteComponent.Layer source, int index)
    {
        if (source.State.IsValid && source.ActualRsi is { } rsi)
        {
            var rsiPath = rsi.Path.ToString();
            if (rsiPath.StartsWith("/Textures/", StringComparison.Ordinal))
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

            var added = _sprite.AddLayer((uid, sprite), layerData, index);
            _sprite.LayerSetDirOffset((uid, sprite), added, source.DirOffset);
            return added;
        }

        _sprite.AddBlankLayer((uid, sprite), index);
        _sprite.LayerSetTexture((uid, sprite), index, source.Texture);
        sprite.LayerSetShader(index, RestoreShaderId.Id);
        _sprite.LayerSetColor((uid, sprite), index, source.Color);
        _sprite.LayerSetScale((uid, sprite), index, source.Scale);
        _sprite.LayerSetRotation((uid, sprite), index, source.Rotation);
        _sprite.LayerSetOffset((uid, sprite), index, source.Offset);
        _sprite.LayerSetVisible((uid, sprite), index, true);
        _sprite.LayerSetRenderingStrategy((uid, sprite), index, source.RenderingStrategy);
        _sprite.LayerSetDirOffset((uid, sprite), index, source.DirOffset);
        return index;
    }

    private static string EraserLayerKey(ProtoId<AnatomyPartPrototype> part)
    {
        return $"{EraserLayerPrefix}{part.Id}";
    }

    private string BuildSignature(EntityUid uid, SpriteComponent sprite, MedicalAnatomyComponent anatomy,
        CoveragePlan plan, CoverageState state)
    {
        var builder = new StringBuilder();
        builder.Append(plan.Decisions);

        foreach (var (part, data) in anatomy.SeveredVisuals.OrderBy(pair => pair.Key.Id, StringComparer.Ordinal))
        {
            builder.Append("severed|").Append(part.Id).Append('|')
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

        var coverageIndices = new HashSet<int>();
        foreach (var key in state.Keys)
        {
            if (_sprite.LayerMapTryGet((uid, sprite), key, out var index, false))
                coverageIndices.Add(index);
        }

        for (var i = 0; i < sprite.LayerData.Count; i++)
        {
            if (coverageIndices.Contains(i))
                continue;

            var layer = sprite.LayerData[i];
            builder.Append("layer|").Append(plan.KnownKeys.GetValueOrDefault(i) ?? $"i{i}").Append('|');
            AppendLayerSignature(builder, layer);
            builder.Append('\n');
        }

        return builder.ToString();
    }

    private static void AppendLayerSignature(StringBuilder builder, SpriteComponent.Layer layer)
    {
        builder.Append(layer.Blank ? "blank" : layer.State.ToString())
            .Append('|').Append(layer.ActualRsi?.Path.ToString() ?? "none")
            .Append('|').Append(layer.Texture != null)
            .Append('|').Append(layer.Color)
            .Append('|').Append(layer.Scale)
            .Append('|').Append(layer.Offset)
            .Append('|').Append(layer.Rotation.Theta)
            .Append('|').Append(layer.ShaderPrototype)
            .Append('|').Append(layer.DirOffset)
            .Append('|').Append(layer.Visible)
            .Append('|').Append(layer.RenderingStrategy)
            .Append('|').Append(layer.Cycle)
            .Append('|').Append(layer.Loop)
            .Append('|').Append(layer.CopyToShaderParameters != null);
    }
}
