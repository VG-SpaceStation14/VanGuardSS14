using System.Linq;
using System.Numerics;
using Content.Shared._VanGuard.Blood;
using Content.Shared._VanGuard.Contamination;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;
using Content.Shared.Forensics.Systems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Inventory;
using Content.Shared.Wall;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VanGuard.Blood;

/// <summary>
/// Leaves blood splashes on walls and floors: touching a wall with bloody hands, and the splatter
/// that flies off a bleeding victim when they are hit.
/// </summary>
/// <remarks>
/// Wall splashes are parented to the wall and drawn just above it. Floor splashes sit on the grid
/// just above the puddles. Evidence is stored on the wall for wall splashes and on the splash itself
/// for floor splashes. Cleaning with a mop wipes both, and soap or space cleaner wipes the evidence
/// together with the visible splash.
/// </remarks>
public sealed partial class BloodSplatSystem : EntitySystem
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
    /// How many splashes one tile can hold before the oldest one is replaced.
    /// </summary>
    public const int MaxSplatsPerTile = 4;

    /// <summary>
    /// Damage a victim has to take before a hit throws blood, like the reference where only some
    /// hits splatter instead of every single one.
    /// </summary>
    public const float SplatterDamageThreshold = 20f;

    /// <summary>
    /// Only blood leaves splashes; juice or oil on the hands just makes them dirty.
    /// </summary>
    private static readonly ProtoId<ReagentPrototype> BloodReagent = "Blood";

    private static readonly string[] FloorSplats =
    [
        "BloodSplatFloor1",
        "BloodSplatFloor2",
        "BloodSplatFloor3",
    ];

    private static readonly string[] Impacts =
    [
        "BloodSplatImpact1",
        "BloodSplatImpact2",
        "BloodSplatImpact3",
    ];

    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContaminationSystem _contamination = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPuddleSystem _puddles = default!;

    private readonly SoundSpecifier _splatSound = new SoundPathSpecifier(
        "/Audio/_VanGuard/Effects/blood_splatter.ogg",
        AudioParams.Default.WithVolume(-4f).WithVariation(0.15f));

    /// <summary>
    /// Time the landing animation plays before the static splash stays on the surface.
    /// </summary>
    private static readonly TimeSpan LandingDelay = TimeSpan.FromSeconds(0.6);

    private readonly HashSet<EntityUid> _nearby = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WallComponent, InteractHandEvent>(OnWallTouched);
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<ProjectileComponent, ProjectileHitEvent>(OnProjectileHit);
        SubscribeLocalEvent<SplatComponent, InteractUsingEvent>(OnSplatUsed);
        SubscribeLocalEvent<SplatComponent, SolutionChangedEvent>(OnSplatSolutionChanged);
        SubscribeLocalEvent<SplatComponent, CleanForensicsDoAfterEvent>(OnSplatCleaned,
            after: [typeof(ForensicsSystem)]);
    }

    /// <summary>
    /// Touching a wall with bloody bare hands leaves a splash and evidence on the wall.
    /// </summary>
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

        var color = contamination.HandColor;
        var dna = contamination.HandDna.ToList();

        ProtoId<ReagentPrototype>? handReagent = contamination.HandReagents.Count > 0
            ? contamination.HandReagents.First()
            : (ProtoId<ReagentPrototype>?) null;

        var roomDirection = delta.Normalized();
        ScheduleWallSplat(wall.Owner, roomDirection, DirectionToSprite(-roomDirection), color, dna, handReagent);

        _contamination.TryWashHands(args.User, HandCost);

        args.Handled = true;
    }

    /// <summary>
    /// A bloody hit throws blood forwards: an impact animation on the victim, a floor splash under
    /// them and another splash in the direction of the hit, or a wall splash if a wall is in the way.
    /// </summary>
    private void OnMeleeHit(Entity<MeleeWeaponComponent> weapon, ref MeleeHitEvent args)
    {
        if (!args.IsHit || !HasBloodyDamage(args.BaseDamage))
            return;

        var damage = args.BaseDamage.GetTotal().Float();

        foreach (var hit in args.HitEntities)
        {
            if (!TryComp<BloodstreamComponent>(hit, out var blood))
                continue;

            if (!_solutions.ResolveSolution(hit, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
                || solution.Contents.Count == 0)
                continue;

            // Blood does not spray from every scratch: damage has to add up before a hit throws it.
            var contamination = EnsureComp<ContaminationComponent>(hit);
            contamination.SplatterDamage += damage;
            if (contamination.SplatterDamage < SplatterDamageThreshold)
                return;

            contamination.SplatterDamage -= SplatterDamageThreshold;

            var color = solution.GetColor(ProtoMan);
            var dna = SharedContaminationSystem.GetSolutionDna(solution);
            var reagent = solution.Contents
                .OrderByDescending(entry => entry.Quantity)
                .First()
                .Reagent
                .Prototype;
            var hitXform = Transform(hit);
            _audio.PlayPvs(_splatSound, hitXform.Coordinates);

            var direction = args.Direction ?? (_transform.GetWorldPosition(hitXform)
                                              - _transform.GetWorldPosition(Transform(args.User)));
            if (direction.LengthSquared() <= 0.001f)
                direction = new Vector2(0f, -1f);

            direction = direction.Normalized();

            ScheduleFloorSplat(hitXform.Coordinates, DirectionToSprite(direction), color, dna, reagent);
            SpawnSplashInDirection(hitXform.Coordinates, direction, color, dna, reagent);

            break;
        }
    }

    /// <summary>
    /// Puts a splash on the floor and, if a wall is ahead, another one on that wall.
    /// </summary>
    private void SpawnSplashInDirection(EntityCoordinates from, Vector2 direction, Color color, List<string>? dna, ProtoId<ReagentPrototype>? reagent)
    {
        var target = from.Offset(direction);

        if (TryFindWall(target, out var wall) && TryComp<WallComponent>(wall, out _))
        {
            ScheduleWallSplat(wall, -direction, DirectionToSprite(direction), color, dna, reagent);
            return;
        }

        ScheduleFloorSplat(target, DirectionToSprite(direction), color, dna, reagent);
    }

    /// <summary>
    /// Finds the wall entity on the tile the coordinates point at.
    /// </summary>
    private bool TryFindWall(EntityCoordinates coordinates, out EntityUid wall)
    {
        wall = EntityUid.Invalid;

        _nearby.Clear();
        _lookup.GetEntitiesInRange(coordinates, 0.6f, _nearby);

        foreach (var uid in _nearby)
        {
            if (!HasComp<WallComponent>(uid))
                continue;

            wall = uid;
            return true;
        }

        return false;
    }

    /// <summary>
    /// A wall splash is a puddle at the base of the wall, offset towards the room so it is visible
    /// on the wall face instead of floating on the 3D wall top. It cleans and evaporates like any
    /// other puddle.
    /// </summary>
    private void ScheduleWallSplat(EntityUid wall, Vector2 roomDirection, Angle rotation, Color color, List<string>? dna, ProtoId<ReagentPrototype>? reagent)
    {
        if (TerminatingOrDeleted(wall))
            return;

        var coordinates = Transform(wall).Coordinates.Offset(roomDirection.Normalized() * 0.5f);
        ScheduleFloorSplat(coordinates, rotation, color, dna, reagent);
    }

    /// <summary>
    /// Plays the landing animation on the floor and leaves the static splash once it finishes.
    /// </summary>
    private void ScheduleFloorSplat(EntityCoordinates coordinates, Angle rotation, Color color, List<string>? dna, ProtoId<ReagentPrototype>? reagent)
    {
        SpawnLanding(coordinates, rotation, color);

        Timer.Spawn(LandingDelay, () =>
        {
            if (!coordinates.IsValid(EntityManager))
                return;

            SpawnFloorSplat(coordinates, rotation, color, dna, reagent);
        });
    }

    private EntityUid? SpawnFloorSplat(EntityCoordinates coordinates, Angle rotation, Color color, List<string>? dna, ProtoId<ReagentPrototype>? reagent)
    {
        if (!HasRoomForSplat(coordinates))
            return null;

        var splat = Spawn(_random.Pick(FloorSplats), coordinates);
        _transform.SetWorldRotation(splat, rotation);

        return ConfigureSplat(splat, color, dna, reagent);
    }

    private EntityUid ConfigureSplat(EntityUid splat, Color color, List<string>? dna, ProtoId<ReagentPrototype>? reagent)
    {
        var comp = EnsureComp<SplatComponent>(splat);
        comp.Color = color;
        comp.CreatedAt = _timing.CurTime;
        Dirty(splat, comp);

        var tint = EnsureComp<BloodTintComponent>(splat);
        tint.Color = color;
        Dirty(splat, tint);

        if (TryComp<PuddleComponent>(splat, out var puddle)
            && _solutions.TryGetSolution(splat, puddle.SolutionName, out var solutionEnt, out var solution))
        {
            // The prototype seeds the solution with a drop of blood so an empty puddle is not
            // removed before this runs. Replace it with the actual source reagent so species
            // blood keeps its own colour.
            solution.RemoveAllSolution();
            solution.AddReagent(reagent ?? BloodReagent, 1);
            _solutions.UpdateChemicals(solutionEnt.Value);
        }

        if (dna is { Count: > 0 })
        {
            var forensics = EnsureComp<ForensicsComponent>(splat);
            forensics.DNAs.UnionWith(dna);
            Dirty(splat, forensics);
        }

        return splat;
    }

    private void SpawnLanding(EntityCoordinates coordinates, Angle rotation, Color color)
    {
        var impact = Spawn(_random.Pick(Impacts), coordinates);
        _transform.SetWorldRotation(impact, rotation);

        var tint = EnsureComp<BloodTintComponent>(impact);
        tint.Color = color;
        Dirty(impact, tint);
    }

    /// <summary>
    /// Whether a tile still has room for another splash.
    /// </summary>
    private bool HasRoomForSplat(EntityCoordinates coordinates)
    {
        var center = _transform.ToWorldPosition(coordinates);
        var count = 0;

        var query = EntityQueryEnumerator<SplatComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var position = _transform.GetWorldPosition(Transform(uid));
            if ((position - center).Length() <= 0.5f)
                count++;
        }

        return count < MaxSplatsPerTile;
    }

    /// <summary>
    /// A floor splash that has been cleaned of evidence disappears with the evidence.
    /// </summary>
    private void OnSplatCleaned(Entity<SplatComponent> splat, ref CleanForensicsDoAfterEvent args)
    {
        if (!args.Cancelled)
            QueueDel(splat.Owner);
    }

    /// <summary>
    /// Bullets make a bleeding victim spray blood just like a melee hit, once the damage is high
    /// enough, matching the reference projectile blood splatter.
    /// </summary>
    private void OnProjectileHit(Entity<ProjectileComponent> projectile, ref ProjectileHitEvent args)
    {
        if (!HasBloodyDamage(args.Damage)
            || args.Damage.GetTotal() <= 10f
            || !TryComp<BloodstreamComponent>(args.Target, out var blood))
            return;

        if (!_solutions.ResolveSolution(args.Target, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            || solution.Contents.Count == 0)
            return;

        var color = solution.GetColor(ProtoMan);
        var dna = SharedContaminationSystem.GetSolutionDna(solution);
        var reagent = solution.Contents
            .OrderByDescending(entry => entry.Quantity)
            .First()
            .Reagent
            .Prototype;
        var targetXform = Transform(args.Target);
        _audio.PlayPvs(_splatSound, targetXform.Coordinates);

        var direction = args.Shooter is { } shooter
            ? _transform.GetWorldPosition(targetXform) - _transform.GetWorldPosition(Transform(shooter))
            : new Vector2(MathF.Cos((float) projectile.Comp.Angle.Theta), MathF.Sin((float) projectile.Comp.Angle.Theta));

        if (direction.LengthSquared() <= 0.001f)
            direction = new Vector2(MathF.Cos((float) projectile.Comp.Angle.Theta), MathF.Sin((float) projectile.Comp.Angle.Theta));

        direction = direction.Normalized();

        ScheduleFloorSplat(targetXform.Coordinates, DirectionToSprite(direction), color, dna, reagent);
        SpawnSplashInDirection(targetXform.Coordinates, direction, color, dna, reagent);
    }

    /// <summary>
    /// Soap or space cleaner wipes a floor splash's evidence and blood. A mop is handled by the
    /// absorbent system, which replaces the blood with water so the splash fades like a puddle.
    /// </summary>
    private void OnSplatUsed(Entity<SplatComponent> splat, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<CleansForensicsComponent>(args.Used))
            return;

        if (TryComp<ForensicsComponent>(splat, out var forensics))
        {
            forensics.DNAs.Clear();
            forensics.Fingerprints.Clear();
            Dirty(splat, forensics);
        }

        QueueDel(splat.Owner);
        args.Handled = true;
    }

    /// <summary>
    /// A floor splash takes its colour from its solution, so mopping blood into water turns it blue
    /// and the water then evaporates like any other puddle.
    /// </summary>
    private void OnSplatSolutionChanged(Entity<SplatComponent> splat, ref SolutionChangedEvent args)
    {
        if (!TryComp<PuddleComponent>(splat, out var puddle)
            || !_solutions.TryGetSolution(splat.Owner,
                puddle.SolutionName,
                out _,
                out var solution))
            return;

        var color = _puddles.GetSolutionColor(solution);
        if (color.A <= 0f)
            return;

        splat.Comp.Color = color;
        Dirty(splat, splat.Comp);

        var tint = EnsureComp<BloodTintComponent>(splat);
        tint.Color = color;
        Dirty(splat, tint);
    }

    /// <summary>
    /// Converts a movement direction into the world rotation for splatter art authored facing south.
    /// The art is single-direction, so the entity rotation gives the exact flight angle in degrees
    /// instead of snapping the splatter to a cardinal direction.
    /// </summary>
    private static Angle DirectionToSprite(Vector2 direction)
    {
        return direction.ToAngle() + Angle.FromDegrees(90);
    }

    private static bool HasBloodyDamage(DamageSpecifier damage)
    {
        return damage.DamageDict.TryGetValue("Blunt", out var blunt) && blunt.Value > 0
               || damage.DamageDict.TryGetValue("Slash", out var slash) && slash.Value > 0
               || damage.DamageDict.TryGetValue("Piercing", out var pierce) && pierce.Value > 0;
    }

    /// <summary>
    ///     Throws blood from a wounded entity: a floor splash, a splash in the given direction and,
    ///     for heavy trauma, splashes to the sides. Optionally stains the hands and equipment of the
    ///     person who caused the wound.
    /// </summary>
    public bool TrySplatter(EntityUid victim, float intensity = 1f, EntityUid? source = null, Vector2? direction = null)
    {
        if (intensity <= 0f || !TryComp<BloodstreamComponent>(victim, out var blood))
            return false;

        if (!_solutions.ResolveSolution(victim, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            || solution.Contents.Count == 0)
            return false;

        var color = solution.GetColor(ProtoMan);
        var dna = SharedContaminationSystem.GetSolutionDna(solution);
        var reagent = solution.Contents
            .OrderByDescending(entry => entry.Quantity)
            .First()
            .Reagent
            .Prototype;

        var xform = Transform(victim);
        var dir = direction ?? new Vector2(0f, -1f);
        if (dir.LengthSquared() <= 0.001f)
            dir = new Vector2(0f, -1f);
        dir = dir.Normalized();

        _audio.PlayPvs(_splatSound, xform.Coordinates);
        ScheduleFloorSplat(xform.Coordinates, DirectionToSprite(dir), color, dna, reagent);
        SpawnSplashInDirection(xform.Coordinates, dir, color, dna, reagent);

        if (intensity >= 2f)
        {
            SpawnSplashInDirection(xform.Coordinates, new Vector2(-dir.Y, dir.X), color, dna, reagent);
            SpawnSplashInDirection(xform.Coordinates, new Vector2(dir.Y, -dir.X), color, dna, reagent);
        }

        if (source is { } user)
        {
            _contamination.TryAddHandContamination(user, Math.Clamp(0.12f * intensity, 0.05f, 0.6f), color, reagent, dna);
            _contamination.TryStainEquipment(
                user, Math.Clamp(0.08f * intensity, 0.03f, 0.5f), color, reagent, dna,
                pattern: ContaminationPattern.Soak);
        }

        return true;
    }

    /// <summary>
    ///     Spills a small puddle of the victim's blood on the floor under them.
    /// </summary>
    public bool SpillBloodAt(EntityUid victim, float amount)
    {
        if (amount <= 0f || !TryComp<BloodstreamComponent>(victim, out var blood))
            return false;

        if (!_solutions.ResolveSolution(victim, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            || solution.Contents.Count == 0)
            return false;

        var reagent = solution.Contents.OrderByDescending(entry => entry.Quantity).First().Reagent.Prototype;
        var spill = new Solution();
        spill.AddReagent(reagent, amount);
        return _puddles.TrySpillAt(Transform(victim).Coordinates, spill, out _);
    }

    /// <summary>
    ///     Stains an item (a surgical tool) with the victim's blood, including DNA and reagent.
    /// </summary>
    public bool TryContaminateItem(EntityUid victim, EntityUid item, float amount = 0.3f)
    {
        if (amount <= 0f || !TryComp<BloodstreamComponent>(victim, out var blood))
            return false;

        if (!_solutions.ResolveSolution(victim, blood.BloodSolutionName, ref blood.BloodSolution, out var solution)
            || solution.Contents.Count == 0)
            return false;

        if (!_contamination.CanBeContaminated(item))
            return false;

        var color = solution.GetColor(ProtoMan);
        var dna = SharedContaminationSystem.GetSolutionDna(solution);
        var reagent = solution.Contents.OrderByDescending(entry => entry.Quantity).First().Reagent.Prototype;
        var contamination = EnsureComp<ContaminationComponent>(item);
        return _contamination.TryExposeContamination(
            (item, contamination), amount, color, reagent, dna, ContaminationPattern.Splash);
    }
}
