#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server._VanGuard.Viewport;
using Content.Shared.CCVar;
using NUnit.Framework;
using Robust.Shared;

namespace Content.IntegrationTests.Tests._VanGuard.Viewport;

[TestFixture]
public sealed class ViewportPvsRangeTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task PvsRangeCoversExpandedViewport()
    {
        await Server.WaitAssertion(() =>
        {
            var cfg = Server.CfgMan;
            var oldWidth = cfg.GetCVar(CCVars.ViewportMaximumWidth);
            var oldRange = cfg.GetCVar(CVars.NetMaxUpdateRange);
            var oldPriority = cfg.GetCVar(CVars.NetPvsPriorityRange);

            try
            {
                foreach (var width in new[] { 29, 40 })
                {
                    cfg.SetCVar(CCVars.ViewportMaximumWidth, width);
                    var required = ViewportPvsRangeSystem.GetRequiredPvsRange(width);

                    Assert.That(cfg.GetCVar(CVars.NetMaxUpdateRange), Is.GreaterThanOrEqualTo(required),
                        $"PVS range must cover a {width}-tile-wide viewport");
                    Assert.That(cfg.GetCVar(CVars.NetPvsPriorityRange), Is.GreaterThanOrEqualTo(required),
                        $"PVS priority range must cover a {width}-tile-wide viewport");
                }
            }
            finally
            {
                cfg.SetCVar(CCVars.ViewportMaximumWidth, oldWidth);
                cfg.SetCVar(CVars.NetMaxUpdateRange, oldRange);
                cfg.SetCVar(CVars.NetPvsPriorityRange, oldPriority);
            }
        });
    }
}
