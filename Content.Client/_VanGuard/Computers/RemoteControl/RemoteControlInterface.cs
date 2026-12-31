// Copyright (c) 2024-2026 Starlight
// Source: StarLight (ss14Starlight/space-station-14), commit d25d46f5f9, MIT.
// viewport implementation is planned for the Remote Viewer stage.
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.GameObjects;

namespace Content.Client._VanGuard.Computers.RemoteControl;

/// <summary>
/// Resolves the entity a viewport is currently showing. The local player
/// viewport is implemented here; remote viewport and RemoteEye support can be
/// extended in this partial class without changing ScreenPostProcess consumers.
/// </summary>
public sealed partial class RemoteControlInterface : EntitySystem
{
    [Dependency] private IPlayerManager _playerManager = default!;

    public IEnumerable<EntityUid> GetViewportEntities()
    {
        var localEntity = _playerManager.LocalSession?.AttachedEntity;
        if (localEntity is { } local)
            yield return local;
    }

    public bool IsRemoteViewport(in OverlayDrawArgs args) => false;

    public bool TryGetViewportEntity(in OverlayDrawArgs args, out EntityUid entity)
    {
        if (_playerManager.LocalSession?.AttachedEntity is { } localEntity
            && TryComp(localEntity, out EyeComponent? eye)
            && args.Viewport.Eye == eye.Eye)
        {
            entity = localEntity;
            return true;
        }

        entity = default;
        return false;
    }

    public bool TryGetViewportEntity(in OverlayDrawArgs args, out EntityUid entity, out EyeComponent eye)
    {
        if (TryGetViewportEntity(args, out entity)
            && TryComp(entity, out EyeComponent? eyeComp)
            && eyeComp is not null
            && args.Viewport.Eye == eyeComp.Eye)
        {
            eye = eyeComp;
            return true;
        }

        entity = default;
        eye = default!;
        return false;
    }
}
