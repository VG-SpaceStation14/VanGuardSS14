using Content.Shared._VanGuard.Contamination;
using Content.Shared.Clothing;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Staining;

/// <summary>
/// Draws contamination as a stain overlay on items and worn clothing.
/// </summary>
/// <remarks>
/// The stain is not a separate sprite and it does not replace the item's icon: every affected sprite
/// layer keeps its original texture and gets the <c>VGStain</c> shader, which re-samples that same
/// texture and blends the stain colour in. That gives per-item shapes for free, works for any state,
/// direction or layer, and honours transparency and sprite bounds.
///
/// Layers that already use a shader (for example <c>unshaded</c> glow layers) are left alone.
/// </remarks>
public sealed partial class StainSystem : EntitySystem
{
    private const string ShaderId = "VGStain";

    /// <summary>
    /// Stains weaker than this are not worth a shader.
    /// </summary>
    private const float MinVisibleStain = 0.03f;

    /// <summary>
    /// Stain opacity at full contamination.
    /// </summary>
    private const float MaxStainAlpha = 0.85f;

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedItemSystem _item = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ContaminationComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ContaminationComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<ContaminationComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ContaminationComponent, EquipmentVisualsUpdatedEvent>(OnEquipmentVisuals);
    }

    private void OnStartup(Entity<ContaminationComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnState(Entity<ContaminationComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refresh(ent);
    }

    private void OnShutdown(Entity<ContaminationComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite))
            Clear((ent.Owner, sprite));
    }

    /// <summary>
    /// Worn clothing is drawn on the wearer's sprite, so the freshly created clothing layers have to
    /// be stained after a render.
    /// </summary>
    private void OnEquipmentVisuals(Entity<ContaminationComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        if (ent.Comp.Level < MinVisibleStain || !TryComp<SpriteComponent>(args.Equipee, out var sprite))
            return;

        var shader = MakeShader(ent);
        foreach (var key in args.RevealedLayers)
        {
            // Displacement layers are helper layers that copy another layer's texture, never stain
            // them directly or the clothing would be stained twice.
            if (key.EndsWith("-displacement"))
                continue;

            if (!_sprite.LayerMapTryGet((args.Equipee, sprite), key, out var index, false))
                continue;

            ApplyToLayer((args.Equipee, sprite), index, shader);
        }
    }

    private void Refresh(Entity<ContaminationComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        var target = (ent.Owner, sprite);
        Clear(target);

        if (ent.Comp.Level >= MinVisibleStain)
        {
            var shader = MakeShader(ent);
            for (var i = 0; i < sprite.LayerData.Count; i++)
                ApplyToLayer(target, i, shader);
        }

        // Ask the item system to re-render worn and in-hand visuals so clothing picks the new state
        // up (or drops the shader when the item was cleaned).
        _item.VisualsChanged(ent.Owner);
    }

    private void ApplyToLayer(Entity<SpriteComponent> sprite, int index, ShaderInstance shader)
    {
        if (!sprite.Comp.TryGetLayer(index, out var layer) || layer == null)
            return;

        if (!layer.Visible || layer.ShaderPrototype != null || layer.CopyToShaderParameters != null)
            return;

        sprite.Comp.LayerSetShader(index, shader, ShaderId);
    }

    private void Clear(Entity<SpriteComponent> sprite)
    {
        for (var i = 0; i < sprite.Comp.LayerData.Count; i++)
        {
            if (sprite.Comp.LayerData[i].ShaderPrototype?.Id != ShaderId)
                continue;

            sprite.Comp.LayerSetShader(i, (ShaderInstance?) null);
        }
    }

    private ShaderInstance MakeShader(Entity<ContaminationComponent> ent)
    {
        var shader = _prototypes.Index<ShaderPrototype>(ShaderId).InstanceUnique();

        var intensity = Math.Clamp(ent.Comp.Level, 0f, 1f) * MaxStainAlpha;
        shader.SetParameter("stain_color", ent.Comp.StainColor.WithAlpha(intensity));

        // Same item keeps the same blotch pattern, different items do not share it.
        shader.SetParameter("stain_seed", ent.Owner.Id % 97 * 0.137f);

        return shader;
    }
}
