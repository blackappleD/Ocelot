using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Ocelot.Services.Translation;
using Ocelot.Services.Translation.Extensions;
using Ocelot.Services.WindowManager;

namespace Ocelot.Windows;

public sealed class MainWindow : OcelotWindow, IMainWindow, IDisposable
{
    private readonly IMainRenderer renderer;

    private readonly ITranslator translator;

    private static readonly Vector2 DefaultSize = new(540, 680);

    private static readonly WindowSizeConstraints FullConstraints = new()
    {
        MinimumSize = new Vector2(510, 320),
        MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
    };

    private Vector2 fullSize = DefaultSize;

    private float minimizedHeight;

    private bool minimized;

    private bool restoring;

    public MainWindow(
        IMainRenderer renderer,
        ITranslator<MainWindow> translator,
        IConfigWindow configWindow,
        IEnumerable<IMainWindowTitleBarContributor> titleBarContributors)
        : base(translator.T("windows.main.title") + "###ocelot.main")
    {
        this.renderer = renderer;
        this.translator = translator;

        Size = DefaultSize;
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = FullConstraints;

        TitleBarButtons.Add(new TitleBarButton
        {
            Click = m =>
            {
                if (m != ImGuiMouseButton.Left)
                {
                    return;
                }

                if (!configWindow.IsOpen && renderer.ConfigGroup is { } group)
                {
                    configWindow.OpenGroup(group);
                    return;
                }

                configWindow.Toggle();
            },
            Icon = FontAwesomeIcon.Cog,
            IconOffset = new Vector2(2, 2),
            ShowTooltip = () => ImGui.SetTooltip(translator.ToggleConfigWindow()),
        });

        foreach (IMainWindowTitleBarContributor contributor in titleBarContributors)
        {
            contributor.Contribute(TitleBarButtons);
        }

        translator.LanguageChanged += UpdateWindowTitle;
        translator.TranslationsChanged += UpdateWindowTitle;
    }

    public override void PreDraw()
    {
        base.PreDraw();

        restoring = minimized && !renderer.Minimized;
        minimized = renderer.Minimized;
        Flags = minimized ? ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar : ImGuiWindowFlags.None;
        SizeConstraints = minimized ? null : FullConstraints;
        SizeCondition = minimized || restoring ? ImGuiCond.Always : ImGuiCond.FirstUseEver;
        Size = minimized ? fullSize with { Y = minimizedHeight } : restoring ? fullSize : DefaultSize;
    }

    protected override void Render()
    {
        float scale = ImGuiHelpers.GlobalScale;
        if (!minimized && !restoring)
        {
            fullSize = ImGui.GetWindowSize() / scale;
        }

        renderer.Render();

        ImGuiStylePtr style = ImGui.GetStyle();
        minimizedHeight = (ImGui.GetCursorPosY() - style.ItemSpacing.Y + style.WindowPadding.Y) / scale;
    }

    private void UpdateWindowTitle()
    {
        WindowName = translator.T(".title") + "###ocelot.main";
    }

    public void Dispose()
    {
        translator.TranslationsChanged -= UpdateWindowTitle;
        translator.LanguageChanged -= UpdateWindowTitle;
    }
}
