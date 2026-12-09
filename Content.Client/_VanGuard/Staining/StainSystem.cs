using Content.Shared._VanGuard.Contamination;
using Content.Shared.Clothing;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Staining;

/// <summary>
/// Draws contamination as a pixel-art stain overlay on items and worn clothing.
/// </summary>
/// <remarks>
/// Stains are separate sprite layers that duplicate the item's own layer (same RSI, state, offset,
/// scale, direction offset) and run the <c>VGStain</c> shader, which re-samples that texture and
/// keeps only the blotch mask. Because the layer copies the item's sprite, stains follow any state,
/// direction or layer and respect the item's shape and bounds, while the original sprite is never
/// replaced.
///
/// The layers belong to us alone: nothing else writes to them, so they cannot be wiped by other
/// visualisers the way a shader applied to the item's own layers would be. Worn clothing overlays
/// are registered in the clothing layer key list, so the clothing renderer removes them on the next
/// render and they never accumulate.
/// </remarks>
public sealed partial class StainSystem : EntitySystem
{
    private const string ShaderId = "VGStain";

    /// <summary>
    /// Prefix for stain layers on an item's own sprite. Clothing layers use the same prefix but live
    /// on the wearer, which is why icon overlays are tracked separately instead of by shader alone.
    /// </summary>
    private const string OverlayPrefix = "vg-stain";

    private const string IconOverlayPrefix = "vg-stain-icon";

    /// <summary>
    /// Stains weaker than this are not worth a layer.
    /// </summary>
    private const float MinVisibleStain = 0.03f;

    /// <summary>
    /// Stain opacity at full contamination.
    /// </summary>
    private const float MaxStainAlpha = 0.9f;

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedItemSystem _item = default!;

    /// <summary>
    /// Stain layers that belong to an item's own sprite, keyed by the item.
    /// </summary>
    private readonly Dictionary<EntityUid, List<string>> _iconOverlays = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ContaminationComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<ContaminationComponent, AppearanceChangeEvent>(OnAppearance);
        SubscribeLocalEvent<ContaminationComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ContaminationComponent, EquipmentVisualsUpdatedEvent>(OnEquipmentVisuals);
    }

    private void OnStartup(Entity<ContaminationComponent> ent, ref ComponentStartup args)
    {
        SyncIcon(ent);
    }

    private void OnState(Entity<ContaminationComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        SyncIcon(ent);
        _item.VisualsChanged(ent.Owner);
    }

    private void OnAppearance(Entity<ContaminationComponent> ent, ref AppearanceChangeEvent args)
    {
        SyncIcon(ent);
    }

    private void OnShutdown(Entity<ContaminationComponent> ent, ref ComponentShutdown args)
    {
        RemoveIconOverlays(ent.Owner);
    }

    /// <summary>
    /// Rebuilds the stain layers on the item's own sprite (floor icon, inventory icon, in-hand
    /// source sprite).
    /// </summary>
    private void SyncIcon(Entity<ContaminationComponent> ent)
    {
        // Only items have an icon worth staining. The body contamination component sits on the mob
        // itself, and rebuilding "icon" layers there would wipe the stains of worn clothing.
        if (!HasComp<ItemComponent>(ent.Owner))
            return;

        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        var target = (ent.Owner, sprite);
        RemoveIconOverlays(ent.Owner);

        if (!TryGetStain(ent, out var shader, out var color))
            return;

        var keys = new List<string>();

        // Walk backwards so inserting a layer never shifts a source layer we still have to copy.
        for (var index = sprite.LayerData.Count - 1; index >= 0; index--)
        {
            if (!IsStainable(sprite.LayerData[index]))
                continue;

            var key = $"{IconOverlayPrefix}-{index}";
            AddOverlay(target, index, key, shader, color);
            keys.Add(key);
        }

        if (keys.Count > 0)
            _iconOverlays[ent.Owner] = keys;
    }

    private void RemoveIconOverlays(EntityUid uid)
    {
        if (!_iconOverlays.Remove(uid, out var keys))
            return;

        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var target = (uid, sprite);
        foreach (var key in keys)
            _sprite.RemoveLayer(target, key);
    }

    /// <summary>
    /// Stains the clothing layers that were just rendered on the wearer.
    /// </summary>
    private void OnEquipmentVisuals(Entity<ContaminationComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        if (!TryGetStain(ent, out var shader, out var color))
            return;

        if (!TryComp<SpriteComponent>(args.Equipee, out var sprite))
            return;

        var target = (args.Equipee, sprite);
        var sources = new List<(int Index, string Key)>();

        foreach (var key in args.RevealedLayers)
        {
            if (key.EndsWith("-displacement") || key.StartsWith(OverlayPrefix))
                continue;

            if (!_sprite.LayerMapTryGet(target, key, out var index, false))
                continue;

            sources.Add((index, key));
        }

        // Highest index first, so layer insertion does not shift the sources below it.
        sources.Sort((a, b) => b.Index.CompareTo(a.Index));

        foreach (var (index, key) in sources)
        {
            if (!IsStainable(sprite.LayerData[index]))
                continue;

            var overlayKey = $"{OverlayPrefix}-{key}";

            // A previous pass may already have created it (for example when the same layer is
            // re-rendered twice); drop the stale copy before inserting the fresh one.
            if (_sprite.LayerMapTryGet(target, overlayKey, out _, false))
                _sprite.RemoveLayer(target, overlayKey);

            // Register the overlay with the clothing renderer so the next render removes it again.
            args.RevealedLayers.Add(overlayKey);
            AddOverlay(target, index, overlayKey, shader, color);
        }
    }

    private bool TryGetStain(Entity<ContaminationComponent> ent, out ShaderInstance shader, out Color color)
    {
        shader = default!;
        color = default;

        if (ent.Comp.Level < MinVisibleStain)
            return false;

        shader = _prototypes.Index<ShaderPrototype>(ShaderId).InstanceUnique();

        // Same item keeps the same blotch pattern, different items do not share it.
        shader.SetParameter("stain_seed", ent.Owner.Id % 97 * 0.137f);

        color = ent.Comp.StainColor.WithAlpha(Math.Clamp(ent.Comp.Level, 0f, 1f) * MaxStainAlpha);
        return true;
    }

    private void AddOverlay(
        Entity<SpriteComponent> target,
        int sourceIndex,
        string key,
        ShaderInstance shader,
        Color color)
    {
        var sprite = target.Comp;
        var source = sprite.LayerData[sourceIndex];
        var index = sourceIndex + 1;

        sprite.AddBlankLayer(index);
        sprite.LayerMapSet(key, index);

        _sprite.LayerSetRsi(target.AsNullable(), index, source.ActualRsi, source.State);
        sprite.LayerSetOffset(index, source.Offset);
        sprite.LayerSetScale(index, source.Scale);
        sprite.LayerSetRotation(index, source.Rotation);
        sprite.LayerSetDirOffset(index, source.DirOffset);
        sprite.LayerSetVisible(index, source.Visible);
        sprite.LayerSetShader(index, shader, ShaderId);
        sprite.LayerSetColor(index, color);
    }

    private static bool IsStainable(SpriteComponent.Layer layer)
    {
        return layer.Visible
               && layer.ActualRsi != null
               && layer.ShaderPrototype == null
               && layer.CopyToShaderParameters == null;
    }
}
