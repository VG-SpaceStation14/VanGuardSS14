using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using System.Linq;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Gives a severed limb the skin colour and markings it had while attached to the body.
/// </summary>
public sealed partial class SeveredLimbAppearanceSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<MedicalPartComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var part, out _))
        {
            if (part.Severed)
                Apply((uid, part));
        }
    }

    private void Apply(Entity<MedicalPartComponent> ent)
    {
        if (!ent.Comp.Severed || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (_sprite.LayerMapTryGet((ent, sprite), "VGSeveredBase", out _, false))
            return;

        Dictionary<Content.Shared.Humanoid.HumanoidVisualLayers, List<Content.Shared.Humanoid.Markings.Marking>>? stored = null;
        if (ent.Comp.SeveredMarkings.Count > 0)
            stored = ent.Comp.SeveredMarkings;
        else if (TryComp<VisualOrganMarkingsComponent>(ent, out var markings))
            stored = markings.Markings;

        var hasMarkings = stored != null && stored.Values.Any(list => list.Count > 0);
        var isTailOrWing = ent.Comp.Part.Id is "Tail" or "Wing";

        if (ent.Comp.SeveredColor is { } severedColor)
            _sprite.LayerSetColor((ent, sprite), 0, severedColor);
        else if (TryComp<VisualOrganComponent>(ent, out var visual))
            _sprite.LayerSetColor((ent, sprite), 0, visual.Profile.SkinColor);

        // A tail/wing organ is a complete silhouette; drawing the body's Tail marking on top of
        // it would show the appendage twice. Use the marking layer instead of the base organ.
        if (isTailOrWing && hasMarkings)
            _sprite.LayerSetVisible((ent, sprite), 0, false);

        if (isTailOrWing)
        {
            sprite.DirectionOverride = Robust.Shared.Maths.Direction.North;
            sprite.EnableDirectionOverride = true;
        }

        var index = 1;
        if (stored != null)
        {
            foreach (var list in stored.Values)
            {
                foreach (var marking in list)
                {
                    if (!_proto.TryIndex(marking.MarkingId, out MarkingPrototype? proto))
                        continue;

                    for (var i = 0; i < proto.Sprites.Count; i++)
                    {
                        var layer = proto.Sprites[i];
                        var layerIndex = _sprite.AddLayer((ent, sprite), layer.Sprite);
                        _sprite.LayerSetColor((ent, sprite), layerIndex,
                            marking.MarkingColors.Count > i ? marking.MarkingColors[i] : Color.White);
                        _sprite.LayerMapSet((ent, sprite), $"VGSevered{index++}", layerIndex);
                    }
                }
            }
        }

        AddChildParts(ent, sprite, ref index);
        _sprite.LayerMapSet((ent, sprite), "VGSeveredBase", 0);
    }

    private void AddChildParts(Entity<MedicalPartComponent> parent, SpriteComponent sprite, ref int index)
    {
        if (!_containers.TryGetContainer(parent.Owner, "VGSeveredChildren", out var container))
            return;

        foreach (var child in container.ContainedEntities)
        {
            if (!TryComp<MedicalPartComponent>(child, out var childPart))
                continue;

            if (TryComp<VisualOrganComponent>(child, out var visual)
                && visual.Data.RsiPath is { } rsi
                && visual.Data.State is { } state
                && AnatomyTextures.Get(rsi, state) is not null)
            {
                var layer = _sprite.AddLayer((parent, sprite),
                    new SpriteSpecifier.Rsi(new ResPath(rsi), state));
                _sprite.LayerSetColor((parent, sprite), layer,
                    childPart.SeveredColor ?? visual.Profile.SkinColor);
                _sprite.LayerMapSet((parent, sprite), $"VGSeveredChild{index++}", layer);
            }

            // Markings of the stored child (for example a tattoo on a hand).
            foreach (var list in childPart.SeveredMarkings.Values)
            {
                foreach (var marking in list)
                {
                    if (!_proto.TryIndex(marking.MarkingId, out MarkingPrototype? proto))
                        continue;

                    for (var i = 0; i < proto.Sprites.Count; i++)
                    {
                        var layer = _sprite.AddLayer((parent, sprite), proto.Sprites[i].Sprite);
                        _sprite.LayerSetColor((parent, sprite), layer,
                            marking.MarkingColors.Count > i ? marking.MarkingColors[i] : Color.White);
                        _sprite.LayerMapSet((parent, sprite), $"VGSeveredChild{index++}", layer);
                    }
                }
            }
        }
    }
}
