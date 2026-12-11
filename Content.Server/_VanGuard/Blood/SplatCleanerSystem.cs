using Content.Shared._VanGuard.Blood;
using Content.Shared._VanGuard.Footprints;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VanGuard.Blood;

/// <summary>
/// Cleans blood splashes and footprints on a single tile, for tile reactions such as space cleaner
/// foam and cleaning grenades.
/// </summary>
public sealed partial class SplatCleanerSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;

    /// <summary>
    /// Removes splashes and footprints on the tile, spending <paramref name="cost"/> per removed
    /// entity from <paramref name="budget"/>.
    /// </summary>
    public FixedPoint2 CleanTile(TileRef tile, FixedPoint2 cost, FixedPoint2 budget)
    {
        if (budget <= 0 || !TryComp<MapGridComponent>(tile.GridUid, out var grid))
            return FixedPoint2.Zero;

        var cleaned = FixedPoint2.Zero;

        var splats = EntityQueryEnumerator<SplatComponent>();
        while (splats.MoveNext(out var uid, out _))
        {
            if (cleaned + cost > budget)
                break;

            if (!IsOnTile(uid, tile, grid))
                continue;

            QueueDel(uid);
            cleaned += cost;
        }

        var prints = EntityQueryEnumerator<FootprintComponent>();
        while (prints.MoveNext(out var uid, out _))
        {
            if (cleaned + cost > budget)
                break;

            if (!IsOnTile(uid, tile, grid))
                continue;

            QueueDel(uid);
            cleaned += cost;
        }

        return cleaned;
    }

    private bool IsOnTile(EntityUid uid, TileRef tile, MapGridComponent grid)
    {
        var xform = Transform(uid);
        if (xform.GridUid != tile.GridUid)
            return false;

        return _maps.GetTileRef((tile.GridUid, grid), xform.Coordinates).GridIndices == tile.GridIndices;
    }
}
