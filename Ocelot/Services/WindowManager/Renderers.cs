namespace Ocelot.Services.WindowManager;

public interface IMainRenderer
{
    void Render();

    string? ConfigGroup => null;

    bool Minimized
    {
        get => false;
        set { }
    }
}

public class NullMainRenderer : IMainRenderer
{
    public void Render()
    {
    }
}

public interface IConfigRenderer
{
    void Render();

    void SelectGroup(string groupKey)
    {
    }

    bool RenderField(Ocelot.Config.IAutoConfig config, string propertyName) => false;
}

public class NullConfigRenderer : IConfigRenderer
{
    public void Render()
    {
    }
}
