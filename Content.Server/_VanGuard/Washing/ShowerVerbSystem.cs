using Content.Shared._VanGuard.Washing;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server._VanGuard.Washing;

/// <summary>
/// Gives the shower's activation verb an icon, so turning it on and off looks like any other
/// machine verb.
/// </summary>
public sealed partial class ShowerVerbSystem : EntitySystem
{
    private static readonly SpriteSpecifier ToggleIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/bubbles.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShowerComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs, after: [typeof(ItemToggleSystem)]);
    }

    private void OnGetVerbs(Entity<ShowerComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!TryComp<ItemToggleComponent>(ent.Owner, out var toggle))
            return;

        var on = Loc.GetString(toggle.VerbToggleOn);
        var off = Loc.GetString(toggle.VerbToggleOff);

        foreach (var verb in args.Verbs)
        {
            if (verb.Icon != null)
                continue;

            if (verb.Text == on || verb.Text == off)
                verb.Icon = ToggleIcon;
        }
    }
}
