using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace Ocelot.Ipc.RotationSolverReborn;

public class RotationSolverRebornIpc(IDalamudPluginInterface plugin) : IRotationSolverRebornIpc
{
    // Don't check HasFunction: it stays false for this call, and RSR was never switched on.
    private readonly ICallGateSubscriber<RSRStateCommandType, object> changeOperatingMode = plugin
        .GetIpcSubscriber<RSRStateCommandType, object>("RotationSolverReborn.ChangeOperatingMode");

    private readonly ICallGateSubscriber<byte, object> changeOperatingModeByte = plugin
        .GetIpcSubscriber<byte, object>("RotationSolverReborn.ChangeOperatingMode");

    public bool IsAvailable
    {
        get
        {
            try
            {
                return changeOperatingMode.HasAction || changeOperatingModeByte.HasAction;
            }
            catch
            {
                return false;
            }
        }
    }

    public bool ChangeOperatingMode(RSRStateCommandType command)
    {
        try
        {
            if (changeOperatingMode.HasAction)
            {
                try
                {
                    changeOperatingMode.InvokeAction(command);
                    return true;
                }
                catch when (changeOperatingModeByte.HasAction)
                {
                    // If the enum call throws, some RSR builds still take the byte call below.
                }
                catch
                {
                    return command == RSRStateCommandType.Off;
                }
            }

            if (changeOperatingModeByte.HasAction)
            {
                try
                {
                    changeOperatingModeByte.InvokeAction((byte)command);
                    return true;
                }
                catch
                {
                    return command == RSRStateCommandType.Off;
                }
            }
        }
        catch
        {
        }

        return false;
    }
}
