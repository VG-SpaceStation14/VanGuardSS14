using Content.Shared._VanGuard.Access;
using Content.Shared._VanGuard.Access.Components;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Item;
using Robust.Client.GameObjects;

namespace Content.Client._VanGuard.Wallet;

/// <summary>
///     Renders the open wallet overlay and mirrors the actual ID card sprite layers into the
///     wallet's transparent window. The card remains the visual source of truth, so job icons and
///     stickers appear without duplicating ID card art into the wallet RSI.
/// </summary>
public sealed partial class WalletVisualizerSystem : VisualizerSystem<IdCardHolderComponent>
{
    private const int MirroredCardLayers = 4;

    [Dependency] private ItemSlotsSystem _itemSlots = default!;

    public override void Initialize()
    {
        base.Initialize();

        // The shared holder system notifies us when its card slot state changes, including initial
        // network state where Appearance does not change. This event is raised when the card's
        // own visuals change (for example when a sticker is applied).
        SubscribeLocalEvent<IdCardHolderComponent, IdCardHolderChangedEvent>(OnHolderChanged);
        SubscribeLocalEvent<IdCardHolderComponent, VisualsChangedEvent>(OnHeldItemVisualsChanged);
    }

    protected override void OnAppearanceChange(EntityUid uid, IdCardHolderComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        UpdateVisuals(uid, component, args.Sprite);
    }

    private void OnHolderChanged(EntityUid uid, IdCardHolderComponent component, IdCardHolderChangedEvent args)
    {
        UpdateVisuals(uid, component);
    }

    private void OnHeldItemVisualsChanged(EntityUid uid, IdCardHolderComponent component, VisualsChangedEvent args)
    {
        if (args.ContainerId == component.SlotId)
            UpdateVisuals(uid, component);
    }

    private void UpdateVisuals(EntityUid uid, IdCardHolderComponent holder, SpriteComponent? walletSprite = null)
    {
        if (!Resolve(uid, ref walletSprite, false))
            return;

        if (!SpriteSystem.LayerMapTryGet((uid, walletSprite), WalletVisualLayers.Base, out _, false))
            return;

        EntityUid? card = null;
        if (_itemSlots.TryGetSlot(uid, holder.SlotId, out var cardSlot) &&
            cardSlot.Item is { } cardUid &&
            HasComp<IdCardComponent>(cardUid))
        {
            card = cardUid;
        }

        if (SpriteSystem.LayerMapTryGet((uid, walletSprite), WalletVisualLayers.Open, out var openLayer, false))
            SpriteSystem.LayerSetVisible((uid, walletSprite), openLayer, card != null);

        SpriteComponent? cardSprite = null;
        if (card is { } cardUidForSprite)
            TryComp(cardUidForSprite, out cardSprite);

        for (var i = 0; i < MirroredCardLayers; i++)
        {
            var key = (WalletVisualLayers)((int)WalletVisualLayers.Card0 + i);
            if (!SpriteSystem.LayerMapTryGet((uid, walletSprite), key, out var mirrorLayer, false))
                break;

            if (cardSprite == null || i >= cardSprite.LayerData.Count)
            {
                SpriteSystem.LayerSetVisible((uid, walletSprite), mirrorLayer, false);
                continue;
            }

            var sourceCard = card!.Value;
            var sourceLayer = cardSprite.LayerData[i];
            var rsi = SpriteSystem.LayerGetEffectiveRsi((sourceCard, cardSprite), i);

            if (rsi == null)
            {
                SpriteSystem.LayerSetVisible((uid, walletSprite), mirrorLayer, false);
                continue;
            }

            var state = SpriteSystem.LayerGetRsiState((sourceCard, cardSprite), i);
            SpriteSystem.LayerSetRsi((uid, walletSprite), mirrorLayer, rsi, state);
            SpriteSystem.LayerSetColor((uid, walletSprite), mirrorLayer, sourceLayer.Color);
            SpriteSystem.LayerSetOffset((uid, walletSprite), mirrorLayer, sourceLayer.Offset);
            SpriteSystem.LayerSetScale((uid, walletSprite), mirrorLayer, sourceLayer.Scale);
            SpriteSystem.LayerSetVisible((uid, walletSprite), mirrorLayer, sourceLayer.Visible);
        }
    }

}
