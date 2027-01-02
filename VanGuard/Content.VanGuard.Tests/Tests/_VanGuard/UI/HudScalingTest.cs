#nullable enable
using System.Numerics;
using Content.Client._VanGuard.Medicine.Anatomy;
using Content.Client._VanGuard.TacticalVisor;
using Content.Client.Hands;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.UI;

[TestFixture]
public sealed class HudScalingTest
{
    [Test]
    public void AnatomyTargetingSelectorScalesWithUIScale()
    {
        var one = SpriteDollView.GetCanvasRect(new Vector2(96, 96), 1f);
        var two = SpriteDollView.GetCanvasRect(new Vector2(96, 96), 2f);

        Assert.That(two.Width, Is.EqualTo(one.Width * 2f).Within(0.001f));
        Assert.That(two.Height, Is.EqualTo(one.Height * 2f).Within(0.001f));
    }

    [Test]
    public void TacticalVisorPanelScalesWithUIScale()
    {
        var one = TacticalVisorOverlay.GetPanelBounds(new UIBox2i(0, 0, 1920, 1080), 1f, out var oneScale);
        var two = TacticalVisorOverlay.GetPanelBounds(new UIBox2i(0, 0, 1920, 1080), 2f, out var twoScale);

        Assert.That(twoScale, Is.EqualTo(oneScale * 2f).Within(0.001f));
        Assert.That(two.Width, Is.GreaterThan(one.Width));
        Assert.That(two.Height, Is.GreaterThan(one.Height));
    }

    [Test]
    public void HeldItemHudScalesOffsetAndHasRoomForLargeUiScale()
    {
        Assert.That(ShowHandItemOverlay.RenderTargetSize, Is.GreaterThanOrEqualTo(128));
        Assert.That(ShowHandItemOverlay.GetHeldItemOffset(28f, 2f), Is.EqualTo(new Vector2(56f, 56f)));
    }
}
