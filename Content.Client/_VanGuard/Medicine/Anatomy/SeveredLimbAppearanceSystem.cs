using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using System.Linq;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Maths;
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

    private sealed class AppliedState
    {
        public readonly List<string> AddedKeys = new();
        public Color BaseColor;
        public bool BaseVisible = true;
        public bool OldEnableDirectionOverride;
        public Direction OldDirectionOverride;
    }

    private readonly Dictionary<EntityUid, AppliedState> _applied = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MedicalPartComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<MedicalPartComponent> ent, ref ComponentShutdown args)
    {
        _applied.Remove(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<MedicalPartComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var part, out var sprite))
        {
            if (part.Severed)
                Apply((uid, part), sprite);
            else if (_applied.ContainsKey(uid))
                Cleanup(uid, sprite);
        }
    }

    private void Apply(Entity<MedicalPartComponent> ent, SpriteComponent sprite)
    {
        if (_sprite.LayerMapTryGet((ent, sprite), "VGSeveredBase", out _, false))
            return;

        var state = new AppliedState
        {
            BaseColor = sprite.LayerData.Count > 0 ? sprite.LayerData[0].Color : Color.White,
            BaseVisible = sprite.LayerData.Count > 0 && sprite.LayerData[0].Visible,
            OldEnableDirectionOverride = sprite.EnableDirectionOverride,
            OldDirectionOverride = sprite.DirectionOverride,
        };

        Dictionary<HumanoidVisualLayers, List<Marking>>? stored = null;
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
            sprite.DirectionOverride = Direction.North;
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
                        var key = $"VGSevered{index++}";
                        _sprite.LayerMapSet((ent, sprite), key, layerIndex);
                        state.AddedKeys.Add(key);
                    }
                }
            }
        }

        AddChildParts(ent, sprite, state, ref index);
        _sprite.LayerMapSet((ent, sprite), "VGSeveredBase", 0);
        _applied[ent] = state;
    }

    private void Cleanup(EntityUid uid, SpriteComponent sprite)
    {
        if (!_applied.Remove(uid, out var state))
            return;

        foreach (var key in state.AddedKeys)
            _sprite.RemoveLayer((uid, sprite), key, logMissing: false);

        _sprite.LayerMapRemove((uid, sprite), "VGSeveredBase");

        if (sprite.LayerData.Count > 0)
        {
            _sprite.LayerSetColor((uid, sprite), 0, state.BaseColor);
            _sprite.LayerSetVisible((uid, sprite), 0, state.BaseVisible);
        }

        sprite.EnableDirectionOverride = state.OldEnableDirectionOverride;
        sprite.DirectionOverride = state.OldDirectionOverride;
    }

    private void AddChildParts(Entity<MedicalPartComponent> parent, SpriteComponent sprite, AppliedState state, ref int index)
    {
        if (!_containers.TryGetContainer(parent.Owner, "VGSeveredChildren", out var container))
            return;

        foreach (var child in container.ContainedEntities)
        {
            if (!TryComp<MedicalPartComponent>(child, out var childPart))
                continue;

            if (TryComp<VisualOrganComponent>(child, out var visual)
                && visual.Data.RsiPath is { } rsi
                && visual.Data.State is { } stateId
                && AnatomyTextures.Get(rsi, stateId) is not null)
            {
                var layer = _sprite.AddLayer((parent, sprite),
                    new SpriteSpecifier.Rsi(new ResPath(rsi), stateId));
                _sprite.LayerSetColor((parent, sprite), layer,
                    childPart.SeveredColor ?? visual.Profile.SkinColor);
                var key = $"VGSeveredChild{index++}";
                _sprite.LayerMapSet((parent, sprite), key, layer);
                state.AddedKeys.Add(key);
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
                        var key = $"VGSeveredChild{index++}";
                        _sprite.LayerMapSet((parent, sprite), key, layer);
                        state.AddedKeys.Add(key);
                    }
                }
            }
        }
    }
}
