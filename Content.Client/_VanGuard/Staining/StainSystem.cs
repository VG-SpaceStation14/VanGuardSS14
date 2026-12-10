using Content.Client.Chemistry.Visualizers;
using Content.Client.DisplacementMap;
using Content.Client.Items.Systems;
using Content.Client.Toggleable;
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Clothing;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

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
    private const string DisplacedShaderId = "VGStainDisplaced";
    private const string DisplacedPrefix = "Displaced";

    /// <summary>
    /// Prefix for stain layers on an item's own sprite. Clothing layers use the same prefix but live
    /// on the wearer, which is why icon overlays are tracked separately instead of by shader alone.
    /// </summary>
    private const string OverlayPrefix = "vg-stain";

    private const string IconOverlayPrefix = "vg-stain-icon";
    private const string InhandOverlayPrefix = "vg-stain-inhand";

    /// <summary>
    /// Stains weaker than this are not worth a layer.
    /// </summary>
    private const float MinVisibleStain = 0.03f;

    /// <summary>
    /// Stain opacity at full contamination.
    /// </summary>
    private const float MaxStainAlpha = 0.8f;

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private ISerializationManager _serialization = default!;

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
        SubscribeLocalEvent<ContaminationComponent, GetInhandVisualsEvent>(OnGetInhandVisuals,
            after: [typeof(ItemSystem), typeof(SolutionContainerVisualsSystem), typeof(ToggleableVisualsSystem)]);
        SubscribeLocalEvent<ContaminationComponent, HeldVisualsUpdatedEvent>(OnHeldVisuals);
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
            AddOverlay(target, index, key, shader, ShaderId, color);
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

        // Garments that use body displacement are drawn through a displacement map. Their stain has
        // to be displaced the same way, so it gets its own shader and a displacement parameter layer
        // bound to the same map as the garment.
        var displacementData = GetDisplacement(args.Equipee, args.Slot);

        foreach (var (index, key) in sources)
        {
            var layer = sprite.LayerData[index];

            var displaced = IsDisplacedLayer(layer);
            if (!displaced && !IsStainable(layer))
                continue;

            var overlayKey = $"{OverlayPrefix}-{key}";

            // A previous pass may already have created it (for example when the same layer is
            // re-rendered twice); drop the stale copy before inserting the fresh one.
            if (_sprite.LayerMapTryGet(target, overlayKey, out _, false))
                _sprite.RemoveLayer(target, overlayKey);

            var overlayShader = displaced ? GetDisplacedShader(ent) : shader;
            var overlayIndex = AddOverlay(target, index, overlayKey, overlayShader, displaced ? DisplacedShaderId : ShaderId, color);

            if (displaced)
            {
                if (displacementData == null)
                {
                    // Without the map the overlay would be drawn un-displaced and sit somewhere
                    // else entirely, so a stain is better skipped than misplaced.
                    _sprite.RemoveLayer(target, overlayKey);
                    continue;
                }

                // Displacement data normally forces its own shader onto the layer; the stain layer
                // has to keep its own shader and only take the map, so the override is dropped.
                var plain = new DisplacementData(displacementData) { ShaderOverride = null };

                if (!_displacement.TryAddDisplacement(plain, target, overlayIndex, overlayKey, out var mapKey))
                {
                    _sprite.RemoveLayer(target, overlayKey);
                    continue;
                }

                args.RevealedLayers.Add(mapKey);
            }

            // Register the overlay with the clothing renderer so the next render removes it again.
            args.RevealedLayers.Add(overlayKey);
        }
    }

    /// <summary>
    /// Adds stain layers for the item's in-hand sprite. The layers mirror the item's own in-hand
    /// layers, so multi-layer items keep their shape, and the hands system cleans them up with the
    /// rest of the in-hand layers.
    /// </summary>
    private void OnGetInhandVisuals(Entity<ContaminationComponent> ent, ref GetInhandVisualsEvent args)
    {
        if (!TryGetStain(ent, out _, out var color))
            return;

        var snapshot = args.Layers.ToArray();
        var index = 0;

        foreach (var (key, data) in snapshot)
        {
            var copy = _serialization.CreateCopy(data, notNullableOverride: true);
            copy.MapKeys = null;
            copy.Shader = ShaderId;
            copy.Color = color;

            args.Layers.Add(($"{InhandOverlayPrefix}-{key}-{index}", copy));
            index++;
        }
    }

    /// <summary>
    /// The hands system adds a displacement map to every in-hand layer, which replaces the layer's
    /// shader with the displacement pass. Hand layers are therefore fixed up after the fact: the
    /// stain shader is restored and, when the layer got a displacement map, the displaced variant is
    /// used so the stain lines up with the item.
    /// </summary>
    private void OnHeldVisuals(Entity<ContaminationComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        if (!TryGetStain(ent, out var plainShader, out var color))
            return;

        if (!TryComp<SpriteComponent>(args.User, out var sprite))
            return;

        var target = (args.User, sprite);

        foreach (var key in args.RevealedLayers)
        {
            if (!key.StartsWith(InhandOverlayPrefix))
                continue;

            if (!_sprite.LayerMapTryGet(target, key, out var index, false))
                continue;

            var displaced = sprite.LayerData[index].ShaderPrototype?.Id.StartsWith(DisplacedPrefix) == true;
            var shader = displaced ? GetDisplacedShader(ent) : plainShader;

            sprite.LayerSetShader(index, shader, displaced ? DisplacedShaderId : ShaderId);
            sprite.LayerSetColor(index, color);
        }
    }

    private ShaderInstance GetDisplacedShader(Entity<ContaminationComponent> ent)
    {
        var shader = _prototypes.Index<ShaderPrototype>(DisplacedShaderId).InstanceUnique();
        shader.SetParameter("stain_seed", ent.Owner.Id % 97 * 0.137f);
        return shader;
    }

    /// <summary>
    /// Looks up the displacement map the wearer uses for a slot, mirroring the clothing renderer's
    /// selection (including sex-specific maps).
    /// </summary>
    private DisplacementData? GetDisplacement(EntityUid equipee, string slot)
    {
        if (!TryComp<InventoryComponent>(equipee, out var inventory))
            return null;

        var data = inventory.Displacements.GetValueOrDefault(slot);

        if (TryComp<HumanoidProfileComponent>(equipee, out var profile))
        {
            switch (profile.Sex)
            {
                case Sex.Male when inventory.MaleDisplacements.Count > 0:
                    data = inventory.MaleDisplacements.GetValueOrDefault(slot);
                    break;
                case Sex.Female when inventory.FemaleDisplacements.Count > 0:
                    data = inventory.FemaleDisplacements.GetValueOrDefault(slot);
                    break;
            }
        }

        return data;
    }

    private static bool IsDisplacedLayer(SpriteComponent.Layer layer)
    {
        return layer.Visible
               && layer.ActualRsi != null
               && layer.CopyToShaderParameters == null
               && layer.ShaderPrototype?.Id.StartsWith(DisplacedPrefix) == true;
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

        // Square root makes a light splash clearly visible while still letting a soaked garment get
        // much darker, which is what repeated steps through a puddle should look like.
        var level = Math.Clamp(ent.Comp.Level, 0f, 1f);
        color = ent.Comp.StainColor.WithAlpha(MathF.Sqrt(level) * MaxStainAlpha);
        return true;
    }

    private int AddOverlay(
        Entity<SpriteComponent> target,
        int sourceIndex,
        string key,
        ShaderInstance shader,
        string shaderId,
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
        sprite.LayerSetShader(index, shader, shaderId);
        sprite.LayerSetColor(index, color);
        return index;
    }

    private static bool IsStainable(SpriteComponent.Layer layer)
    {
        return layer.Visible
               && layer.ActualRsi != null
               && layer.ShaderPrototype == null
               && layer.CopyToShaderParameters == null;
    }
}
