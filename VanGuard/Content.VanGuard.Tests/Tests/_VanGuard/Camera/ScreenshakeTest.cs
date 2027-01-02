#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._VanGuard.Camera;
using Content.Shared.Camera;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using NUnit.Framework;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VanGuard.Camera;

[TestFixture]
public sealed class ScreenshakeTest : GameTest
{
    [Test]
    public async Task EyeRotationHookAppliesBaseRotation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid uid = default;

        await Server.WaitPost(() =>
        {
            uid = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.EnsureComponent<EyeComponent>(uid);
            SEntMan.EnsureComponent<ContentEyeComponent>(uid);
        });

        await Server.WaitAssertion(() =>
        {
            var eye = SEntMan.GetComponent<EyeComponent>(uid);
            var eyes = SEntMan.System<SharedContentEyeSystem>();
            eyes.SetBaseRotation(uid, Angle.FromDegrees(30));
            eyes.UpdateEyeRotation((uid, eye));

            Assert.That(eye.Rotation.Degrees, Is.EqualTo(30).Within(0.01f));
        });
    }

    [Test]
    public async Task ScreenshakeModifiesEyeOffsetAndRotationEvents()
    {
        var map = await Pair.CreateTestMap();
        EntityUid uid = default;

        await Server.WaitPost(() =>
        {
            uid = SSpawnAtPosition("MobHuman", map.GridCoords);
        });
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var clientUid = ToClientUid(uid);
            var timing = Client.ResolveDependency<IGameTiming>();
            var start = timing.CurTime - TimeSpan.FromSeconds(0.1);
            var command = new ScreenshakeCommand(
                new ScreenshakeParameters { Trauma = 1f, DecayRate = 0.1f, Frequency = 0.1f },
                new ScreenshakeParameters { Trauma = 1f, DecayRate = 0.1f, Frequency = 0.1f },
                start,
                timing.CurTime + TimeSpan.FromSeconds(1));
            CEntMan.EnsureComponent<ScreenshakeComponent>(clientUid).Commands.Add(command);

            var offsetEvent = new GetEyeOffsetEvent();
            CEntMan.EventBus.RaiseLocalEvent(clientUid, ref offsetEvent);
            var rotationEvent = new GetEyeRotationEvent();
            CEntMan.EventBus.RaiseLocalEvent(clientUid, ref rotationEvent);

            Assert.That(offsetEvent.Offset.Length(), Is.GreaterThan(0f));
            Assert.That(rotationEvent.Rotation.Theta, Is.Not.EqualTo(0f).Within(0.0001f));
        });
    }

    [Test]
    public async Task ClientContentEyeAppliesBaseRotation()
    {
        var map = await Pair.CreateTestMap();
        EntityUid uid = default;

        await Server.WaitPost(() =>
        {
            uid = SSpawnAtPosition("MobHuman", map.GridCoords);
        });
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            CEntMan.System<SharedContentEyeSystem>().SetBaseRotation(ToClientUid(uid), Angle.FromDegrees(45));
        });
        await RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            var eye = CEntMan.GetComponent<EyeComponent>(ToClientUid(uid));
            Assert.That(eye.Rotation.Degrees, Is.EqualTo(45).Within(0.1f));
        });
    }

    [Test]
    public async Task ScreenshakeApiAddsActiveCommand()
    {
        var map = await Pair.CreateTestMap();
        EntityUid uid = default;

        await Server.WaitPost(() =>
        {
            uid = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.EnsureComponent<EyeComponent>(uid);
        });

        await Server.WaitAssertion(() =>
        {
            var shake = SEntMan.System<ScreenshakeSystem>();
            shake.Screenshake(uid,
                new ScreenshakeParameters { Trauma = 0.5f },
                new ScreenshakeParameters { Trauma = 0.1f });

            var component = SEntMan.GetComponent<ScreenshakeComponent>(uid);
            Assert.That(component.Commands, Has.Count.EqualTo(1));
        });
    }
}
