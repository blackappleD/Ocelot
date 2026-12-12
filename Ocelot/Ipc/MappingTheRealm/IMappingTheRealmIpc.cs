using System.Numerics;

namespace Ocelot.Ipc.MappingTheRealm;

public interface IMappingTheRealmIpc
{
    bool IsAvailable { get; }

    bool HasPartialPaths { get; }

    bool IsPathing();

    MappingTheRealmMovement GetMovement();

    Task PathTo(uint territory, Vector3 position, CancellationToken token, MovementOptions? options = null);

    Task<Vector3> PathToAllowPartial(uint territory, Vector3 position, CancellationToken token, MovementOptions? options = null);

    Task PathToArea(uint territory, Vector3 center, float radius, bool includeHeight, CancellationToken token, MovementOptions? options = null);

    Task PathToInteractable(uint territory, Vector3 position, uint baseId, float range, CancellationToken token, MovementOptions? options = null);

    void Stop();
}

public readonly record struct MappingTheRealmMovement(bool UseMount, uint MountId, bool UseSprint)
{
    public static readonly MappingTheRealmMovement Default = new(true, 0, true);
}

// Field names must match MappingTheRealm's MovementOptions; they are copied over by name.
public sealed record MovementOptions
{
    public static readonly MovementOptions OnFoot = new() { UseMount = false };

    public bool? UseMount { get; init; }

    public bool? UseMountRoulette { get; init; }

    public uint? MountId { get; init; }

    public bool? UseFlight { get; init; }

    public bool? UseSprint { get; init; }

    public uint? MinMountDistance { get; init; }

    public uint? MinRunDistance { get; init; }

    public bool? UseAetherytes { get; init; }

    public bool? UseAethernet { get; init; }

    public bool? UseWarps { get; init; }
}
