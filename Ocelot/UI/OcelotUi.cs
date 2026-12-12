using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Ocelot.Extensions;

namespace Ocelot.UI;

public static class OcelotUi
{
    public static readonly Vector4 Header = new(0.85f, 0.72f, 0.35f, 1f);
    public static readonly Vector4 Muted = OcelotTheme.Slate;

    public const float FrameRounding = 4f;
    public static readonly Vector2 FramePadding = new(8f, 4f);
    public static readonly Vector2 ItemSpacing = new(8f, 6f);

    public static float HelpMarkerWidth => ImGui.GetFontSize() + ImGui.GetStyle().ItemInnerSpacing.X;

    public static void HelpMarker(Func<bool, string> text)
    {
        // Without AllowWhenDisabled, a disabled setting never shows its tooltip.
        bool hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled);
        bool enabled = ImGui.IsItemHovered();

        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            ImGui.TextColored(Muted, FontAwesomeIcon.QuestionCircle.ToIconString());
        }

        hovered |= ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled);
        enabled |= ImGui.IsItemHovered();
        if (hovered)
        {
            PropertyInfoExtensions.DrawWrappedTooltip(text(!enabled));
        }
    }

    public static void PushFieldStyle()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, FrameRounding);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, FramePadding);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, ItemSpacing);
    }

    public static void PopFieldStyle()
    {
        ImGui.PopStyleVar(3);
    }
}
