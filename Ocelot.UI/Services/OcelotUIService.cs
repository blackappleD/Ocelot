using Ocelot.Graphics;
using Ocelot.Services.UI;

namespace Ocelot.UI.Services;

public partial class OcelotUIService(IBrandingService branding) : IUIService
{
    private uint ColorToImGui(Color? color)
    {
        return (color ?? branding.Text).ToRgba();
    }
}
