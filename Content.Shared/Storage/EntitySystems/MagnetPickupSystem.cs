using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage.Components;
using Content.Shared.Whitelist;
using Content.Shared._VanGuard.Mining.OreBags; // VG-Tweak
// VG-Tweak Start
using Content.Shared._VanGuard.Animation.ItemMove;
// VG-Tweak End
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Shared.Storage.EntitySystems;

/// <summary>
/// <see cref="MagnetPickupComponent"/>
/// </summary>
public sealed partial class MagnetPickupSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    // VG-Tweak Start
    [Dependency] private SharedItemMoveAnimationSystem _itemAnimations = default!;
    // VG-Tweak End
    [Dependency] private EntityWhitelistSystem _whitelistSystem = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private static readonly TimeSpan ScanDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Reused list of nearby pickup candidates so we can sort them deterministically without allocating every scan.
    /// </summary>
    private readonly List<EntityUid> _nearby = [];


    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MagnetPickupComponent, MapInitEvent>(OnMagnetMapInit);
    }

    private void OnMagnetMapInit(EntityUid uid, MagnetPickupComponent component, MapInitEvent args)
    {
        component.NextScan = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<MagnetPickupComponent, StorageComponent, TransformComponent, MetaDataComponent>();
        var currentTime = _timing.CurTime;

        while (query.MoveNext(out var uid, out var comp, out var storage, out var xform, out var meta))
        {
            if (comp.NextScan > currentTime)
                continue;

            comp.NextScan += ScanDelay;
            Dirty(uid, comp);

            var parentUid = xform.ParentUid;

            if (comp.RequireActiveHand && (!_hands.TryGetActiveItem(parentUid, out var activeItem) || activeItem != uid))
                continue;

            if (comp.SlotFlags != null)
            {
                if (!_inventory.TryGetContainingSlot((uid, xform, meta), out var slotDef))
                    continue;

                if ((slotDef.SlotFlags & comp.SlotFlags) == 0x0)
                    continue;
            }

            // No space
            if (!_storage.HasSpace((uid, storage)))
                continue;

            var playedSound = false;
            var finalCoords = xform.Coordinates;
            var moverCoords = _transform.GetMoverCoordinates(uid, xform);
            _nearby.Clear();
            _nearby.AddRange(_lookup.GetEntitiesInRange(uid, comp.Range, LookupFlags.Dynamic | LookupFlags.Sundries));
            _nearby.Sort((a, b) => GetNetEntity(a).CompareTo(GetNetEntity(b)));

            foreach (var near in _nearby)
            {
                if (_whitelistSystem.IsWhitelistFail(storage.Whitelist, near))
                    continue;

                // VG-Tweak Start: smart ore bags skip ores in their ignore list.
                if (TryComp<SmartOreBagComponent>(uid, out var smartBag))
                {
                    var nearMeta = MetaData(near);
                    if (nearMeta.EntityPrototype != null && smartBag.IgnoredOres.Contains(nearMeta.EntityPrototype.ID))
                        continue;
                }
                // VG-Tweak End

                if (!_physicsQuery.TryGetComponent(near, out var physics) || physics.BodyStatus != BodyStatus.OnGround)
                    continue;

                if (near == parentUid)
                    continue;

                // TODO: Probably move this to storage somewhere when it gets cleaned up
                // TODO: This sucks but you need to fix a lot of stuff to make it better
                // the problem is that stack pickups delete the original entity, which is fine, but due to
                // game state handling we can't show a lerp animation for it.
                var nearXform = Transform(near);
                var nearMap = _transform.GetMapCoordinates(near, xform: nearXform);
                var nearCoords = _transform.ToCoordinates(moverCoords.EntityId, nearMap);
                var nearAngle = nearXform.LocalRotation;

                if (!_storage.Insert(uid, near, out var stacked, user: parentUid, storageComp: storage, playSound: !playedSound))
                    continue;

                // VG-Tweak Start
                // Insert raises the transition for entities that still exist. A fully merged stack
                // deletes the original entity, so animate the receiving stack instead.
                if (stacked != null && TerminatingOrDeleted(near))
                {
                    _itemAnimations.Play(stacked.Value,
                        ItemMoveAnimationKind.Store,
                        nearCoords,
                        finalCoords,
                        nearAngle,
                        uid);
                }
                // VG-Tweak End

                playedSound = true;
            }
        }
    }
}
