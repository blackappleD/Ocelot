using Genesis;

namespace Ocelot.Windows;

public abstract class OcelotWindow(string name) : ThemedWindow(name), IWindow
{
    protected abstract void Render();

    protected override void DrawContent() => Render();
}
