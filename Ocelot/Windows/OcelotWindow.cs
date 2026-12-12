using Dalamud.Interface.Windowing;
using Ocelot.UI;

namespace Ocelot.Windows;

public abstract class OcelotWindow(string name) : Window(name), IWindow
{
    protected abstract void Render();

    public override void PreDraw()
    {
        OcelotTheme.Push();
    }

    public override void PostDraw()
    {
        OcelotTheme.Pop();
    }

    public override void Draw()
    {
        Render();
    }
}
