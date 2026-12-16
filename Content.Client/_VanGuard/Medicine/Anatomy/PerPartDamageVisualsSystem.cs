using System.Linq;
using Content.Shared._VanGuard.Medicine.Anatomy;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;

namespace Content.Client._VanGuard.Medicine.Anatomy;

/// <summary>
///     Draws brute/burn overlays per body zone instead of applying the total body damage to every
///     layer, like SS13 does. VanGuard's existing damage overlay sprites are reused.
/// </summary>
/// <remarks>
///     Hands and feet share the arm/leg overlay because the stock overlay RSI has no separate
///     states for them; tail and wing have no overlay art in the stock assets.
/// </remarks>
public sealed partial class PerPartDamageVisualsSystem : EntitySystem
{
    private static readonly int[] Thresholds = { 10, 20, 30, 50, 70, 100 };

    private static readonly (HumanoidVisualLayers Layer, string Zone, ProtoId<AnatomyPartPrototype>[] Parts)[] Zones =
    {
        (HumanoidVisualLayers.Chest, "Chest", new ProtoId<AnatomyPartPrototype>[] { "Torso" }),
        (HumanoidVisualLayers.Head, "Head", new ProtoId<AnatomyPartPrototype>[] { "Head" }),
        (HumanoidVisualLayers.LArm, "LArm", new ProtoId<AnatomyPartPrototype>[] { "ArmLeft", "HandLeft" }),
        (HumanoidVisualLayers.RArm, "RArm", new ProtoId<AnatomyPartPrototype>[] { "ArmRight", "HandRight" }),
        (HumanoidVisualLayers.LLeg, "LLeg", new ProtoId<AnatomyPartPrototype>[] { "LegLeft", "FootLeft" }),
        (HumanoidVisualLayers.RLeg, "RLeg", new ProtoId<AnatomyPartPrototype>[] { "LegRight", "FootRight" }),
    };

    private static readonly ProtoId<DamageTypePrototype>[] BruteTypes = { "Blunt", "Slash", "Piercing" };
    private static readonly ProtoId<DamageTypePrototype>[] BurnTypes = { "Heat", "Shock", "Cold", "Caustic" };

    [Dependency] private SpriteSystem _sprite = default!;

    private float _accumulator;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < 0.25f)
            return;

        _accumulator = 0f;

        var query = EntityQueryEnumerator<MedicalAnatomyComponent, BodyComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var body, out var sprite))
        {
            if (body.Organs == null)
                continue;

            var bloodColor = GetBloodColor(uid);

            var parts = new Dictionary<string, MedicalPartComponent>();
            foreach (var organ in body.Organs.ContainedEntities)
            {
                if (TryComp<MedicalPartComponent>(organ, out var part) && !part.Severed)
                    parts[part.Part.Id] = part;
            }

            // The stock visualizer would colour every layer with the total body damage.
            EnsureOverlays(uid, sprite);
            HideStockLayers(uid, sprite);

            foreach (var (layer, zone, zoneParts) in Zones)
            {
                var brute = 0f;
                var burn = 0f;
                var present = false;
                var bleeding = false;

                foreach (var partId in zoneParts)
                {
                    if (!parts.TryGetValue(partId.Id, out var part))
                        continue;

                    present = true;
                    brute += GroupDamage(part.Damage, BruteTypes);
                    burn += GroupDamage(part.Damage, BurnTypes);
                    bleeding |= part.BleedRate > 0f && !part.BleedSuppressed;
                }

                SetOverlay(uid, sprite, zone, "Brute", present ? brute : 0f, bloodColor, bleeding);
                SetOverlay(uid, sprite, zone, "Burn", present ? burn : 0f, Color.White, false);
                _ = layer;
            }
        }
    }

    private Color GetBloodColor(EntityUid uid)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var blood))
            return Color.Red;

        var contents = blood.BloodReferenceSolution.Contents;
        if (contents.Count == 0)
            return Color.Red;

        if (!ProtoMan.TryIndex<ReagentPrototype>(contents[0].Reagent.Prototype, out var reagent))
            return Color.Red;

        return reagent.SubstanceColor;
    }

    private void EnsureOverlays(EntityUid uid, SpriteComponent sprite)
    {
        foreach (var (layer, zone, _) in Zones)
        {
            foreach (var group in new[] { "Brute", "Burn" })
            {
                var key = $"VG{zone}{group}";
                if (_sprite.LayerMapTryGet((uid, sprite), key, out _, false))
                    continue;

                if (!_sprite.LayerMapTryGet((uid, sprite), layer, out var baseIndex, false))
                    continue;

                var rsi = group == "Brute"
                    ? "/Textures/Mobs/Effects/brute_damage.rsi"
                    : "/Textures/Mobs/Effects/burn_damage.rsi";

                var index = _sprite.AddLayer((uid, sprite),
                    new SpriteSpecifier.Rsi(new(rsi), $"{zone}_{group}_10"), baseIndex + 1);
                _sprite.LayerMapSet((uid, sprite), key, index);
                _sprite.LayerSetVisible((uid, sprite), index, false);

                if (group == "Brute")
                    _sprite.LayerSetColor((uid, sprite), index, Color.Red);
            }
        }
    }

    private void HideStockLayers(EntityUid uid, SpriteComponent sprite)
    {
        foreach (var (_, zone, _) in Zones)
        {
            foreach (var group in new[] { "Brute", "Burn" })
            {
                var key = $"{zone}{group}";
                if (_sprite.LayerMapTryGet((uid, sprite), key, out var index, false))
                    _sprite.LayerSetVisible((uid, sprite), index, false);
            }
        }
    }

    private void SetOverlay(EntityUid uid, SpriteComponent sprite, string zone, string group, float damage, Color color, bool bleeding)
    {
        var key = $"VG{zone}{group}";
        if (!_sprite.LayerMapTryGet((uid, sprite), key, out var index, false))
            return;

        if (bleeding)
            damage = MathF.Max(damage, Thresholds[0]);

        if (damage < Thresholds[0])
        {
            _sprite.LayerSetVisible((uid, sprite), index, false);
            return;
        }

        var threshold = Thresholds[0];
        foreach (var value in Thresholds)
        {
            if (damage >= value)
                threshold = value;
        }

        _sprite.LayerSetRsiState((uid, sprite), index, new RSI.StateId($"{zone}_{group}_{threshold}"));
        _sprite.LayerSetColor((uid, sprite), index, color);
        _sprite.LayerSetVisible((uid, sprite), index, true);
    }

    private static float GroupDamage(DamageSpecifier damage, ProtoId<DamageTypePrototype>[] types)
    {
        var total = 0f;
        foreach (var type in types)
        {
            if (damage.DamageDict.TryGetValue(type, out var value))
                total += value.Float();
        }

        return total;
    }
}
