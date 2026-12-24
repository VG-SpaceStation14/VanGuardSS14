using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Access.Systems;
using Content.Shared._VanGuard.Access.Components;
using Content.Server._VanGuard.Radio;
using Content.Client._VanGuard.Wallet;
using Content.Server._VanGuard.Wallet.Components;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared._VanGuard.Sticker;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Station.Systems;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Systems;
using Content.Shared.StatusIcon.Components;
using Content.Shared.Storage;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VanGuard;

/// <summary>
///     Covers the round-start PDA/ID/wallet relocation and the generic ID holder.
/// </summary>
public sealed class WalletIntegrationTests : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: playTimeTracker
  id: PlayTimeWalletTester

- type: startingGear
  id: WalletTesterGear
  equipment:
    back: ClothingBackpack

- type: loadout
  id: WalletTesterJumpsuit
  equipment:
    jumpsuit: ClothingUniformJumpsuitColorGrey

- type: loadoutGroup
  id: WalletTesterJumpsuitGroup
  name: generic-unknown
  loadouts:
  - WalletTesterJumpsuit

- type: loadout
  id: WalletTesterPDA
  equipment:
    id: CargoPDA

- type: loadoutGroup
  id: WalletTesterIDGroup
  name: generic-unknown
  loadouts:
  - WalletTesterPDA

- type: loadout
  id: WalletTesterBelt
  equipment:
    belt: ClothingBeltSecurityFilled

- type: loadoutGroup
  id: WalletTesterBeltGroup
  name: generic-unknown
  minLimit: 0
  maxLimit: 1
  loadouts:
  - WalletTesterBelt

- type: loadout
  id: WalletTesterPockets
  equipment:
    pocket1: Lighter
    pocket2: Lighter

- type: loadoutGroup
  id: WalletTesterPocketsGroup
  name: generic-unknown
  minLimit: 0
  maxLimit: 1
  loadouts:
  - WalletTesterPockets

- type: roleLoadout
  id: JobWalletTester
  groups:
  - WalletTesterJumpsuitGroup
  - WalletTesterIDGroup
  - Trinkets
  - WalletTesterBeltGroup
  - WalletTesterPocketsGroup

- type: job
  id: WalletTester
  name: job-name-cargotech
  playTimeTracker: PlayTimeWalletTester
  startingGear: WalletTesterGear
  icon: JobIconCargoTechnician
  access:
  - Cargo
";

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
    };

    private EntityUid SpawnTester(bool wallet = false, bool belt = false, bool pockets = false)
    {
        var profile = new HumanoidCharacterProfile();
        var loadout = new RoleLoadout("JobWalletTester");
        loadout.SetDefault(profile, null, SProtoMan, force: true);

        if (wallet)
            Assert.That(loadout.AddLoadout("Trinkets", "Wallet", SProtoMan), Is.True, "Could not select the wallet loadout.");

        if (belt)
            Assert.That(loadout.AddLoadout("WalletTesterBeltGroup", "WalletTesterBelt", SProtoMan), Is.True, "Could not select the belt loadout.");

        if (pockets)
            Assert.That(loadout.AddLoadout("WalletTesterPocketsGroup", "WalletTesterPockets", SProtoMan), Is.True, "Could not select the pocket loadout.");

        profile.SetLoadout(loadout);

        var stationSystem = SEntMan.System<StationSpawningSystem>();
        var tester = stationSystem.SpawnPlayerMob(TestMap!.GridCoords, job: "WalletTester", profile, station: null);
        return tester;
    }

    [Test]
    public async Task TestDefaultRoundStartLayout()
    {
        var pair = Pair;
        var server = pair.Server;
        await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var idCards = SEntMan.System<IdCardSystem>();
            var itemSlots = SEntMan.System<ItemSlotsSystem>();

            var tester = SpawnTester();
            try
            {
                Assert.That(SEntMan.TryGetComponent<StartingIdentityFinalizedComponent>(tester, out _), Is.True, "The round-start identity finalizer did not run.");
                Assert.That(inventory.TryGetSlotEntity(tester, "id", out var idItem), Is.True);
                Assert.That(idItem, Is.Not.Null);
                Assert.That(PrototypeId(idItem.Value), Is.EqualTo("CargoIDCard"));

                Assert.That(inventory.TryGetSlotEntity(tester, "belt", out var beltItem), Is.True);
                Assert.That(beltItem, Is.Not.Null);
                Assert.That(PrototypeId(beltItem.Value), Is.EqualTo("CargoPDA"));

                var pda = SEntMan.GetComponent<PdaComponent>(beltItem.Value);
                Assert.That(pda.ContainedId, Is.Null, "The round-start PDA still contains the ID card.");

                Assert.That(idCards.TryFindIdCard(tester, out var foundCard), Is.True);
                Assert.That(foundCard.Value.Owner, Is.EqualTo(idItem.Value));
                Assert.That(itemSlots.TryGetSlot(idItem.Value, "wallet-id", out _), Is.False);
                Assert.That(CountInTree<IdCardComponent>(tester), Is.EqualTo(1), "The round-start layout must contain exactly one ID card.");
            }
            finally
            {
                SEntMan.DeleteEntity(tester);
            }
        });
    }

    [Test]
    public async Task TestWalletRoundStartLayoutAndAccess()
    {
        var pair = Pair;
        var server = pair.Server;
        await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var idCards = SEntMan.System<IdCardSystem>();
            var itemSlots = SEntMan.System<ItemSlotsSystem>();
            var accessReader = SEntMan.System<AccessReaderSystem>();
            var idExaminable = SEntMan.System<IdExaminableSystem>();
            var radio = SEntMan.System<RadioJobIconSystem>();

            var tester = SpawnTester(wallet: true);
            try
            {
                Assert.That(inventory.TryGetSlotEntity(tester, "id", out var idItem), Is.True);
                Assert.That(idItem, Is.Not.Null);
                Assert.That(PrototypeId(idItem.Value), Is.EqualTo("ClothingWallet"));

                Assert.That(itemSlots.TryGetSlot(idItem.Value, "wallet-id", out var idSlot), Is.True);
                Assert.That(idSlot, Is.Not.Null);
                Assert.That(idSlot!.Item, Is.Not.Null);
                Assert.That(PrototypeId(idSlot.Item.Value), Is.EqualTo("CargoIDCard"));

                Assert.That(inventory.TryGetSlotEntity(tester, "belt", out var beltItem), Is.True);
                Assert.That(beltItem, Is.Not.Null);
                Assert.That(PrototypeId(beltItem.Value), Is.EqualTo("CargoPDA"));
                Assert.That(SEntMan.GetComponent<PdaComponent>(beltItem.Value).ContainedId, Is.Null);

                Assert.That(idCards.TryFindIdCard(tester, out var foundCard), Is.True);
                Assert.That(foundCard.Value.Owner, Is.EqualTo(idSlot!.Item.Value));

                Assert.That(accessReader.FindAccessTags(tester).Any(tag => tag.Id == "Cargo"), Is.True);
                Assert.That(CountInTree<IdCardComponent>(tester), Is.EqualTo(1), "The round-start layout must contain exactly one ID card.");
                Assert.That(CountInTree<IdCardHolderComponent>(tester), Is.EqualTo(1), "The round-start layout must contain exactly one wallet.");
                Assert.That(idExaminable.GetInfo(tester), Is.Not.Null);
                Assert.That(radio.GetIconMarkup(tester), Does.Contain("JobIconCargoTechnician"));

                var recordKey = new StationRecordKey(1, tester);
                SEntMan.System<StationRecordsSystem>().SetIdKey(idItem.Value, recordKey);
                Assert.That(SEntMan.TryGetComponent<StationRecordKeyStorageComponent>(idSlot!.Item.Value, out var cardStorage), Is.True,
                    "The station record key was not assigned to the card inside the wallet.");
                Assert.That(cardStorage!.Key, Is.EqualTo(recordKey));
                Assert.That(SEntMan.HasComponent<StationRecordKeyStorageComponent>(idItem.Value), Is.False,
                    "The station record key was assigned to the wallet instead of the card.");

                var jobStatus = SEntMan.EnsureComponent<JobStatusComponent>(tester);
                SEntMan.System<JobStatusSystem>().UpdateStatus(tester);
                Assert.That(jobStatus.JobStatusIcon?.Id, Is.EqualTo("JobIconCargoTechnician"));
            }
            finally
            {
                SEntMan.DeleteEntity(tester);
            }
        });
    }

    [Test]
    public async Task TestBeltAndPocketFallbacks()
    {
        var pair = Pair;
        var server = pair.Server;
        await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();

            var pocketTester = SpawnTester(belt: true);
            try
            {
                Assert.That(inventory.TryGetSlotEntity(pocketTester, "belt", out var beltItem), Is.True);
                Assert.That(beltItem, Is.Not.Null);
                Assert.That(PrototypeId(beltItem.Value), Is.EqualTo("ClothingBeltSecurityFilled"));

                Assert.That(inventory.TryGetSlotEntity(pocketTester, "pocket1", out var pocketItem), Is.True);
                Assert.That(pocketItem, Is.Not.Null);
                Assert.That(PrototypeId(pocketItem.Value), Is.EqualTo("CargoPDA"));
            }
            finally
            {
                SEntMan.DeleteEntity(pocketTester);
            }

            var backpackTester = SpawnTester(belt: true, pockets: true);
            try
            {
                Assert.That(inventory.TryGetSlotEntity(backpackTester, "belt", out var beltItem), Is.True);
                Assert.That(beltItem, Is.Not.Null);
                Assert.That(PrototypeId(beltItem.Value), Is.EqualTo("ClothingBeltSecurityFilled"));

                Assert.That(inventory.TryGetSlotEntity(backpackTester, "pocket1", out var pocket1), Is.True);
                Assert.That(pocket1, Is.Not.Null);
                Assert.That(PrototypeId(pocket1.Value), Is.EqualTo("Lighter"));
                Assert.That(inventory.TryGetSlotEntity(backpackTester, "pocket2", out var pocket2), Is.True);
                Assert.That(pocket2, Is.Not.Null);
                Assert.That(PrototypeId(pocket2.Value), Is.EqualTo("Lighter"));

                Assert.That(inventory.TryGetSlotEntity(backpackTester, "back", out var backItem), Is.True);
                Assert.That(backItem, Is.Not.Null);
                Assert.That(SEntMan.TryGetComponent<StorageComponent>(backItem.Value, out var backStorage), Is.True);
                Assert.That(backStorage!.Container.ContainedEntities.Any(ent => PrototypeId(ent) == "CargoPDA"), Is.True);
            }
            finally
            {
                SEntMan.DeleteEntity(backpackTester);
            }
        });
    }

    [Test]
    public async Task TestPdaOwnerNameUpdatesAfterRename()
    {
        var pair = Pair;
        var server = pair.Server;
        await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var tester = SpawnTester(wallet: true);
            try
            {
                Assert.That(inventory.TryGetSlotEntity(tester, "belt", out var beltItem), Is.True);
                Assert.That(beltItem, Is.Not.Null);
                Assert.That(PrototypeId(beltItem.Value), Is.EqualTo("CargoPDA"));

                var pda = SEntMan.GetComponent<PdaComponent>(beltItem.Value);
                Assert.That(pda.OwnerName, Is.Not.Null);

                SEntMan.System<MetaDataSystem>().SetEntityName(tester, "Renamed Wallet Tester");

                Assert.That(pda.OwnerName, Is.EqualTo("Renamed Wallet Tester"),
                    "Renaming a player whose ID card is in a wallet should still update the PDA owner name.");
            }
            finally
            {
                SEntMan.DeleteEntity(tester);
            }
        });
    }

    [Test]
    public async Task TestWalletGeneralStorageRejectsIdCards()
    {
        var pair = Pair;
        var server = pair.Server;
        await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var storage = SEntMan.System<Content.Server.Storage.EntitySystems.StorageSystem>();
            var wallet = SSpawn("ClothingWallet");
            var idCard = SSpawn("CargoIDCard");
            var lighter = SSpawn("Lighter");

            Assert.That(storage.Insert(wallet, idCard, out _), Is.False, "The general wallet storage accepted an ID card.");
            Assert.That(storage.Insert(wallet, lighter, out _), Is.True, "The general wallet storage rejected a tiny item.");
        });
    }

    private int CountInTree<T>(EntityUid root) where T : IComponent
    {
        var count = 0;
        var children = SEntMan.GetComponent<TransformComponent>(root).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (SEntMan.HasComponent<T>(child))
                count++;

            count += CountInTree<T>(child);
        }

        return count;
    }

    private string PrototypeId(EntityUid uid)
    {
        return SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty;
    }
}

/// <summary>
///     Verifies the client-side wallet window mirrors the actual ID card sprite layers.
/// </summary>
public sealed class WalletVisualsTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        PreloadClientResources = true,
    };

    [Test]
    public async Task WalletWindowMirrorsCardLayers()
    {
        EntityUid wallet = default;
        EntityUid card = default;

        await Client.WaitAssertion(() =>
        {
            wallet = CSpawn("ClothingWallet");
            card = CSpawn("CargoIDCard");
            var slots = CEntMan.System<ItemSlotsSystem>();
            var spriteSystem = CEntMan.System<SpriteSystem>();
            var walletSprite = CEntMan.GetComponent<SpriteComponent>(wallet);
            var cardSprite = CEntMan.GetComponent<SpriteComponent>(card);

            Assert.That(slots.TryInsert(wallet, "wallet-id", card, null), Is.True);

            Assert.That(spriteSystem.LayerMapTryGet((wallet, walletSprite), WalletVisualLayers.Open, out var openLayer, false), Is.True);
            Assert.That(spriteSystem.LayerMapTryGet((wallet, walletSprite), WalletVisualLayers.Card0, out var cardLayer, false), Is.True);
            Assert.That(walletSprite.LayerData[openLayer].Visible, Is.True, "The open-wallet overlay should be visible with a card inserted.");
            Assert.That(walletSprite.LayerData[cardLayer].Visible, Is.True, "The ID card base layer should be mirrored into the window.");
            Assert.That(walletSprite.LayerData[cardLayer].State, Is.EqualTo(cardSprite.LayerData[0].State),
                "The mirrored card layer should use the real ID card base state.");

            Assert.That(spriteSystem.LayerMapTryGet((card, cardSprite), "Sticker", out _, false), Is.True);
            CEntMan.System<AppearanceSystem>().SetData(card, IdCardVisuals.StickerOverlay, "gray");
        });

        await Pair.RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            var spriteSystem = CEntMan.System<SpriteSystem>();
            var walletSprite = CEntMan.GetComponent<SpriteComponent>(wallet);
            var cardSprite = CEntMan.GetComponent<SpriteComponent>(card);
            Assert.That(spriteSystem.LayerMapTryGet((card, cardSprite), "Sticker", out var sourceStickerLayer, false), Is.True);

            var mirrorStickerKey = (WalletVisualLayers)((int)WalletVisualLayers.Card0 + sourceStickerLayer);
            Assert.That(spriteSystem.LayerMapTryGet((wallet, walletSprite), mirrorStickerKey, out var mirrorStickerLayer, false), Is.True);
            Assert.That(cardSprite.LayerData[sourceStickerLayer].Visible, Is.True,
                "The sticker visualizer should reveal the sticker layer on the card.");
            Assert.That(walletSprite.LayerData[mirrorStickerLayer].Visible, Is.True,
                "The wallet should mirror the sticker layer after the card appearance changes.");
            Assert.That(walletSprite.LayerData[mirrorStickerLayer].State, Is.EqualTo(cardSprite.LayerData[sourceStickerLayer].State),
                "The mirrored sticker layer should match the card's sticker state.");
        });

        await Client.WaitAssertion(() =>
        {
            var slots = CEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(wallet, "wallet-id", out var idSlot), Is.True);
            Assert.That(idSlot!.ContainerSlot, Is.Not.Null);
            Assert.That(CEntMan.System<ContainerSystem>().Remove(card, idSlot.ContainerSlot!, reparent: false, force: true), Is.True);
        });

        await Pair.RunTicksSync(1);

        await Client.WaitAssertion(() =>
        {
            var spriteSystem = CEntMan.System<SpriteSystem>();
            var walletSprite = CEntMan.GetComponent<SpriteComponent>(wallet);
            Assert.That(spriteSystem.LayerMapTryGet((wallet, walletSprite), WalletVisualLayers.Open, out var openLayer, false), Is.True);
            Assert.That(spriteSystem.LayerMapTryGet((wallet, walletSprite), WalletVisualLayers.Card0, out var cardLayer, false), Is.True);
            Assert.That(walletSprite.LayerData[openLayer].Visible, Is.False, "Removing the ID card should close the wallet window.");
            Assert.That(walletSprite.LayerData[cardLayer].Visible, Is.False, "Removing the ID card should hide its mirrored layers.");
        });
    }
}
