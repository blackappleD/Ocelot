using System.Reflection;
using Dalamud.Bindings.ImGui;
using Genesis;
using Ocelot.Services.Translation;

namespace Ocelot.Extensions;

public static class PropertyInfoExtensions
{
    private static string GetFieldKeyBase(this PropertyInfo prop, Type owner)
    {
        var config = owner.Name.Replace("Config", "").ToSnakeCase();
        var field = prop.Name.ToSnakeCase();

        return $"config.{config}.fields.{field}";
    }

    public static string GetFieldLabelKey(this PropertyInfo prop, Type owner)
    {
        return $"{prop.GetFieldKeyBase(owner)}.label";
    }

    public static string GetFieldTooltipKey(this PropertyInfo prop, Type owner)
    {
        return $"{prop.GetFieldKeyBase(owner)}.tooltip";
    }

    public static string GetFieldTooltipDisabledKey(this PropertyInfo prop, Type owner)
    {
        return $"{prop.GetFieldKeyBase(owner)}.tooltip_disabled";
    }

    public static string Label(this PropertyInfo prop, Type owner, ITranslator translator)
    {
        var key = prop.GetFieldLabelKey(owner);
        return translator.T(key);
    }

    public static string? Help(this PropertyInfo prop, Type owner, ITranslator translator) =>
        TextOrNull(prop.GetFieldTooltipKey(owner), translator);

    public static string? DisabledHelp(this PropertyInfo prop, Type owner, ITranslator translator) =>
        TextOrNull(prop.GetFieldTooltipDisabledKey(owner), translator);

    public static void Tooltip(this PropertyInfo prop, Type owner, ITranslator translator) =>
        Widgets.HelpMarker(prop.Help(owner, translator), prop.DisabledHelp(owner, translator));

    private static string? TextOrNull(string key, ITranslator translator) =>
        translator.Has(key) ? translator.T(key) : null;

    public static void DrawWrappedTooltip(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }
}
