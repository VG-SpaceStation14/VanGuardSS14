using Content.Shared.GameTicking;
using Content.Shared._VanGuard.Camera;
using Robust.Shared.Player;

namespace Content.Shared.Gravity;

public abstract partial class SharedGravitySystem
{
    [Dependency] private ScreenshakeSystem _shake = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private EntityQuery<GravityComponent> _gravityQuery = default!;

    protected const float GravityKick = 100.0f;
    protected const float ShakeCooldown = 0.2f;

    private void UpdateShake()
    {
        var curTime = Timing.CurTime;
        var query = EntityQueryEnumerator<GravityShakeComponent>();

        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.NextShake <= curTime)
            {
                if (comp.ShakeTimes == 0 || !_gravityQuery.TryGetComponent(uid, out var gravity))
                {
                    RemCompDeferred<GravityShakeComponent>(uid);
                    continue;
                }

                ShakeGrid(uid, gravity);
                comp.ShakeTimes--;
                comp.NextShake += TimeSpan.FromSeconds(ShakeCooldown);
                Dirty(uid, comp);
            }
        }
    }

    public void StartGridShake(EntityUid uid, GravityComponent? gravity = null)
    {
        if (Terminating(uid))
            return;

        if (!Resolve(uid, ref gravity, false))
            return;

        // Avoid the round-start gravity-failure shake.
        if (Timing.CurTime - _ticker.RoundStartTimeSpan < TimeSpan.FromSeconds(10))
            return;

        var shakeParams = new ScreenshakeParameters
        {
            Trauma = 0.8f,
            DecayRate = 0.04f,
            Frequency = 0.015f,
        };
        _shake.Screenshake(Filter.BroadcastGrid(uid), shakeParams, null);

        if (!TryComp<GravityShakeComponent>(uid, out var shake))
        {
            shake = AddComp<GravityShakeComponent>(uid);
            shake.NextShake = Timing.CurTime;
        }

        shake.ShakeTimes = 10;
        Dirty(uid, shake);
    }

    protected virtual void ShakeGrid(EntityUid uid, GravityComponent? comp = null) {}
}
