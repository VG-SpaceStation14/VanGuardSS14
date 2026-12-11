using Content.Shared._VanGuard.Lathe;
using Content.Shared.Lathe;
using Content.Shared.SprayPainter;
using Content.Shared.SprayPainter.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._VanGuard.Lathe;

/// <summary>
/// Applies stripe skins to lathes and keeps their names in sync. The paint state is stored on the
/// entity so a painted lathe survives saving and loading a map.
/// </summary>
public sealed partial class LatheStripeSystem : EntitySystem
{
    private static readonly ProtoId<PaintableGroupPrototype> AutolatheStripeGroup = "AutolatheStripe";
    private static readonly ProtoId<PaintableGroupPrototype> ProtolatheStripeGroup = "ProtolatheStripe";
    private static readonly EntProtoId AutolatheBase = "Autolathe";
    private static readonly EntProtoId ProtolatheBase = "Protolathe";

    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LatheStripePaintedComponent, MapInitEvent>(OnLatheMapInit);
        SubscribeLocalEvent<LatheComponent, EntityPaintedEvent>(OnLathePainted);
    }

    private void OnLatheMapInit(Entity<LatheStripePaintedComponent> ent, ref MapInitEvent args)
    {
        var painted = ent.Comp;
        var meta = MetaData(ent);

        // A preset mapping prototype already has its style. A serialized painted state from a
        // previous map save also gets reapplied here; Appearance itself is not map-serialized.
        if (painted.Style is { } style)
        {
            var expected = GetName(style);

            if (painted.AppliedName == null)
            {
                if (!IsKnownName(meta.EntityName, style))
                {
                    // The mapper renamed this particular lathe. Keep that name.
                    painted.CustomName = true;
                }
                else
                {
                    painted.AppliedName = meta.EntityName;
                }
            }
            else if (meta.EntityName != painted.AppliedName)
            {
                painted.CustomName = true;
            }

            _appearance.SetData(ent, PaintableVisuals.Prototype, style);

            if (!painted.CustomName)
                SetName(ent, style, painted);

            return;
        }

        if (painted.BaseStyle is { } baseStyle)
        {
            var baseName = GetName(baseStyle);
            if (painted.AppliedName == null)
            {
                if (!IsKnownName(meta.EntityName, baseStyle))
                    painted.CustomName = true;
                else
                    painted.AppliedName = meta.EntityName;
            }
            else if (meta.EntityName != painted.AppliedName)
            {
                painted.CustomName = true;
            }

            _appearance.SetData(ent, PaintableVisuals.Prototype, baseStyle);

            if (!painted.CustomName)
                SetName(ent, baseStyle, painted);
        }
    }

    private void OnLathePainted(Entity<LatheComponent> ent, ref EntityPaintedEvent args)
    {
        var painted = EnsureComp<LatheStripePaintedComponent>(ent);
        var meta = MetaData(ent);

        if (painted.BaseStyle == null)
            painted.BaseStyle = args.Group == AutolatheStripeGroup ? AutolatheBase : ProtolatheBase;

        // Detect a manual rename. Once somebody renamed the lathe, painting must never touch the
        // name again, not even when switching back to the basic style.
        if (!painted.CustomName)
        {
            if (painted.AppliedName != null && meta.EntityName != painted.AppliedName)
                painted.CustomName = true;
            else if (painted.AppliedName == null && painted.BaseStyle is { } baseStyle &&
                     !IsKnownName(meta.EntityName, baseStyle))
                painted.CustomName = true;
        }

        var styleProto = ProtoMan.Index(args.Prototype);
        var isSkin = styleProto.TryComp<LatheStripeSkinComponent>(out _, EntityManager.ComponentFactory);

        painted.Style = isSkin ? args.Prototype : (EntProtoId?) null;

        var appliedStyle = painted.Style ?? painted.BaseStyle;
        if (appliedStyle is { } style)
            _appearance.SetData(ent, PaintableVisuals.Prototype, style);

        if (!painted.CustomName && appliedStyle is { } shownStyle)
            SetName(ent, shownStyle, painted);

        Dirty(ent, painted);
    }

    private void SetName(EntityUid uid, EntProtoId style, LatheStripePaintedComponent painted)
    {
        var name = GetName(style);
        _metaData.SetEntityName(uid, name, raiseEvents: false);
        painted.AppliedName = name;
    }

    private string GetName(EntProtoId style)
    {
        if (Loc.TryGetString($"ent-{style.Id}", out var localized))
            return localized;

        return ProtoMan.Index(style).Name;
    }

    /// <summary>
    /// True when the current name is either the English prototype name or its localized version,
    /// meaning it is still our name and not a manual rename.
    /// </summary>
    private bool IsKnownName(string current, EntProtoId style)
    {
        return current == GetName(style) || current == ProtoMan.Index(style).Name;
    }
}
