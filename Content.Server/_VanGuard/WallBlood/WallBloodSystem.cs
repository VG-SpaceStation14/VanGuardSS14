using Content.Shared._VanGuard.Contamination;
using Content.Shared._VanGuard.WallBlood;
using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;
using Content.Shared.Forensics.Systems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Wall;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.WallBlood;

/// <summary>
/// Leaves blood splashes on walls when someone with bloody hands touches them.
/// </summary>
/// <remarks>
/// The splash is parented to the wall and drawn just above the wall sprite. Evidence (DNA and
/// fingerprints) is stored on the wall itself instead of the splash, so using a tool on the wall is
/// never intercepted by a decorative entity. Cleaning the wall with soap or space cleaner wipes the
/// evidence through the forensics system and this system removes the visible splashes after it.
/// </remarks>
public sealed partial class WallBloodSystem : EntitySystem
{
    /// <summary>
    /// Minimum blood on the hands for a touch to leave a splash.
    /// </summary>
    public const float HandThreshold = 0.15f;

    /// <summary>
    /// Blood removed from the hands by one splash.
    /// </summary>
    public const float HandCost = 0.1f;

    /// <summary>
    /// How many splashes one wall can hold before the oldest one is replaced.
    /// </summary>
    public const int MaxDecalsPerWall = 4;

    /// <summary>
    /// Only blood leaves splashes on walls; juice or oil on the hands just makes them dirty.
    /// </summary>
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";

    private static readonly string[] DecalPrototypes =
    [
        "VGWallBloodSplatter1",
        "VGWallBloodSplatter2",
        "VGWallBloodSplatter3",
    ];

    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContaminationSystem _contamination = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WallComponent, InteractHandEvent>(OnWallTouched);
        SubscribeLocalEvent<WallComponent, CleanForensicsDoAfterEvent>(OnWallCleaned,
            after: [typeof(ForensicsSystem)]);
    }

    private void OnWallTouched(Entity<WallComponent> wall, ref InteractHandEvent args)
    {
        if (args.Handled || TerminatingOrDeleted(args.User))
            return;

        if (!TryComp<ContaminationComponent>(args.User, out var contamination)
            || contamination.HandLevel < HandThreshold
            || !contamination.HandReagents.Contains(BloodReagent))
            return;

        // Blood on gloves stays on the gloves; it does not print the wall.
        if (_inventory.TryGetSlotEntity(args.User, "gloves", out _))
            return;

        var wallXform = Transform(wall);
        var userXform = Transform(args.User);

        var delta = _transform.GetWorldPosition(userXform) - _transform.GetWorldPosition(wallXform);
        if (delta.LengthSquared() <= 0.001f)
            return;

        // Keep the wall from accumulating an unbounded pile of splashes.
        RemoveOldestIfFull(wall.Owner);

        var decal = Spawn(_random.Pick(DecalPrototypes), wallXform.Coordinates);
        _transform.SetParent(decal, wall.Owner);

        // The sprite is four-directional; point it at the person who touched the wall.
        _transform.SetLocalRotation(decal, delta.ToAngle() - _transform.GetWorldRotation(wallXform));

        var comp = EnsureComp<WallBloodComponent>(decal);
        comp.Color = contamination.HandColor;
        comp.Amount = HandCost;
        comp.CreatedAt = _timing.CurTime;
        Dirty(decal, comp);

        // The evidence lives on the wall, not on the decorative entity.
        var forensics = EnsureComp<ForensicsComponent>(wall.Owner);
        forensics.DNAs.UnionWith(contamination.HandDna);

        if (TryComp<FingerprintComponent>(args.User, out var fingerprint)
            && fingerprint.Fingerprint is { } print)
        {
            forensics.Fingerprints.Add(print);
        }

        _contamination.TryWashHands(args.User, HandCost);

        args.Handled = true;
    }

    /// <summary>
    /// Removes the oldest splash when a wall already has the maximum number of them.
    /// </summary>
    private void RemoveOldestIfFull(EntityUid wall)
    {
        var oldest = EntityUid.Invalid;
        var oldestTime = TimeSpan.MaxValue;
        var count = 0;

        var children = Transform(wall).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<WallBloodComponent>(child, out var blood))
                continue;

            count++;

            if (blood.CreatedAt >= oldestTime)
                continue;

            oldestTime = blood.CreatedAt;
            oldest = child;
        }

        children.Dispose();

        if (count >= MaxDecalsPerWall && oldest != EntityUid.Invalid)
            QueueDel(oldest);
    }

    /// <summary>
    /// Soap or space cleaner has just wiped the wall's evidence; remove the visible splashes with it.
    /// </summary>
    private void OnWallCleaned(Entity<WallComponent> wall, ref CleanForensicsDoAfterEvent args)
    {
        if (args.Cancelled)
            return;

        var children = Transform(wall).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<WallBloodComponent>(child))
                QueueDel(child);
        }

        children.Dispose();
    }
}
