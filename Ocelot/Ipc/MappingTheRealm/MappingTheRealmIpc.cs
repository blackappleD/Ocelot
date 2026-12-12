using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using System.Numerics;

namespace Ocelot.Ipc.MappingTheRealm;

public class MappingTheRealmIpc(IDalamudPluginInterface plugin) : IMappingTheRealmIpc
{
    // Older versions reject the options argument.
    private const int RequiredApiVersion = 5;

    private readonly ICallGateSubscriber<int> version = plugin.GetIpcSubscriber<int>("MappingTheRealm.ApiVersion");

    private readonly ICallGateSubscriber<bool> isPathing = plugin.GetIpcSubscriber<bool>("MappingTheRealm.IsPathing");

    private readonly ICallGateSubscriber<uint, Vector3, MovementOptions?, Task> pathTo =
        plugin.GetIpcSubscriber<uint, Vector3, MovementOptions?, Task>("MappingTheRealm.PathTo");

    private readonly ICallGateSubscriber<uint, Vector3, MovementOptions?, Task<(bool ReachedDestination, uint TerritoryId, Vector3 Position)>> pathToAllowPartial =
        plugin.GetIpcSubscriber<uint, Vector3, MovementOptions?, Task<(bool, uint, Vector3)>>("MappingTheRealm.PathToAllowPartial");

    private readonly ICallGateSubscriber<uint, Vector3, float, bool, MovementOptions?, Task> pathToArea =
        plugin.GetIpcSubscriber<uint, Vector3, float, bool, MovementOptions?, Task>("MappingTheRealm.PathToArea");

    private readonly ICallGateSubscriber<uint, Vector3, uint, float, MovementOptions?, Task> pathToInteractable =
        plugin.GetIpcSubscriber<uint, Vector3, uint, float, MovementOptions?, Task>("MappingTheRealm.PathToInteractable");

    private readonly ICallGateSubscriber<(bool UseMount, bool UseMountRoulette, uint MountId, bool UseFlight, bool UseSprint, uint MinMountDistance, uint MinRunDistance)> movementPolicy =
        plugin.GetIpcSubscriber<(bool, bool, uint, bool, bool, uint, uint)>("MappingTheRealm.GetMovementPolicy");

    private readonly ICallGateSubscriber<object> stop = plugin.GetIpcSubscriber<object>("MappingTheRealm.Stop");

    public bool IsAvailable
    {
        get
        {
            try
            {
                return version.HasFunction && version.InvokeFunc() >= RequiredApiVersion;
            }
            catch
            {
                return false;
            }
        }
    }

    public bool HasPartialPaths => pathToAllowPartial.HasFunction;

    public bool IsPathing()
    {
        try
        {
            return isPathing.InvokeFunc();
        }
        catch
        {
            return false;
        }
    }

    public MappingTheRealmMovement GetMovement()
    {
        try
        {
            var policy = movementPolicy.InvokeFunc();
            return new(policy.UseMount, policy.UseMountRoulette ? 0 : policy.MountId, policy.UseSprint);
        }
        catch
        {
            return MappingTheRealmMovement.Default;
        }
    }

    public Task PathTo(uint territory, Vector3 position, CancellationToken token, MovementOptions? options = null) =>
        Run(() => pathTo.InvokeFunc(territory, position, options), token);

    public async Task<Vector3> PathToAllowPartial(uint territory, Vector3 position, CancellationToken token, MovementOptions? options = null)
    {
        Task<(bool ReachedDestination, uint TerritoryId, Vector3 Position)>? route = null;
        await Run(() => route = pathToAllowPartial.InvokeFunc(territory, position, options), token);
        return (await route!).Position;
    }

    public Task PathToArea(uint territory, Vector3 center, float radius, bool includeHeight, CancellationToken token, MovementOptions? options = null) =>
        Run(() => pathToArea.InvokeFunc(territory, center, radius, includeHeight, options), token);

    public Task PathToInteractable(uint territory, Vector3 position, uint baseId, float range, CancellationToken token, MovementOptions? options = null) =>
        Run(() => pathToInteractable.InvokeFunc(territory, position, baseId, range, options), token);

    public void Stop()
    {
        try
        {
            stop.InvokeAction();
        }
        catch
        {
            // Emergency Stop calls this, so it must not throw when MTR is gone.
        }
    }

    private async Task Run(Func<Task> start, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Task route = start();
        try
        {
            await route.WaitAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Call Stop() here: one registered on the token never ran.
            Stop();
            throw;
        }
    }
}
