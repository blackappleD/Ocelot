using ECommons;

namespace Ocelot.ECommons.Services;

public interface IECommonsInitProvider
{
    Module[] GetModules();
}

public class ECommonsInitProvider : IECommonsInitProvider
{
    public Module[] GetModules()
    {
        // Not Module.All: its unused hooks run out of space after repeated reloads.
        return [Module.ObjectFunctions];
    }
}
