using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Ocelot.Config.Fields;
using Ocelot.Config.Renderers;
using Ocelot.Extensions;
using Ocelot.Graphics;
using Ocelot.Services.Translation;
using Ocelot.Services.WindowManager;
using Ocelot.UI;

namespace Ocelot.Config;

public class ConfigRenderer : IConfigRenderer
{
    private sealed record Page(IAutoConfig Config, ConfigGroupAttribute? Group)
    {
        public string Id => Config.GetType().Name;
    }

    private sealed record Card(string? Section, List<(PropertyInfo Prop, UIFieldAttribute Attr)> Fields);

    private readonly ITranslator translator;

    private readonly IServiceProvider services;

    private readonly IConfigSaver saver;

    private readonly ITextureProvider textures;

    private readonly IDalamudPluginInterface plugin;

    private readonly string? logoPath;

    private readonly List<Page> pages;

    private readonly OcelotWidgets.MenuState menu = new();

    private readonly Dictionary<Type, (object Renderer, MethodInfo Render)> renderers = [];

    private readonly Dictionary<Type, List<Card>> cardsByType = [];

    private string current = string.Empty;

    private string matchedFor = string.Empty;

    private Dictionary<string, (int Hits, HashSet<int>? Cards)>? matches;

    private bool pendingSave;

    public ConfigRenderer(
        IEnumerable<IAutoConfig> registered,
        IServiceProvider services,
        IConfigSaver saver,
        ITranslator translator,
        ITextureProvider textures,
        IDalamudPluginInterface plugin)
    {
        this.services = services;
        this.saver = saver;
        this.translator = translator;
        this.textures = textures;
        this.plugin = plugin;

        string logo = Path.Combine(plugin.AssemblyLocation.DirectoryName ?? ".", "icon.png");
        logoPath = File.Exists(logo) ? logo : null;

        pages = registered
            .Where(c => c is not null && c.GetType().GetCustomAttribute<ConfigHiddenAttribute>() == null)
            .Select(c => new Page(c, c.GetType().GetCustomAttribute<ConfigGroupAttribute>()))
            .OrderBy(p => p.Group != null)
            .ThenBy(p => p.Group?.GroupOrder)
            .ThenBy(p => p.Group?.Key, StringComparer.Ordinal)
            .ThenBy(p => p.Group?.Order)
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .ToList();
        current = pages.FirstOrDefault()?.Id ?? string.Empty;
    }

    private (object Renderer, MethodInfo Render) GetRenderer(UIFieldAttribute attr)
    {
        var attrType = attr.GetType();
        if (renderers.TryGetValue(attrType, out var cached))
        {
            return cached;
        }

        var serviceType = typeof(IFieldRenderer<>).MakeGenericType(attrType);
        var renderer = services.GetService(serviceType) ?? ActivatorUtilities.CreateInstance(services, attr.RendererType);
        var type = renderer.GetType().GetInterfaces().First(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IFieldRenderer<>));
        cached = (renderer, type.GetMethod("Render")!);
        renderers[attrType] = cached;
        return cached;
    }

    private List<Card> GetCards(Type type)
    {
        if (cardsByType.TryGetValue(type, out var cards))
        {
            return cards;
        }

        cards = [];
        var fields = type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(prop => (Prop: prop, Attr: prop.GetCustomAttributes().OfType<UIFieldAttribute>().SingleOrDefault()))
            .Where(x => x.Attr is not null)
            .OrderBy(x => x.Attr!.Order)
            .ThenBy(x => x.Prop.Name, StringComparer.Ordinal);

        foreach (var (prop, attr) in fields)
        {
            if (cards.Count == 0 || (!string.IsNullOrEmpty(attr!.Section) && attr.Section != cards[^1].Section))
            {
                cards.Add(new Card(attr!.Section, []));
            }

            cards[^1].Fields.Add((prop, attr!));
        }

        cardsByType[type] = cards;
        return cards;
    }

    public void SelectGroup(string groupKey)
    {
        var page = pages.FirstOrDefault(p => p.Group?.Key == groupKey)
                   ?? pages.FirstOrDefault(p => Snake(p.Config.GetType()) == groupKey);
        if (page != null)
        {
            current = page.Id;
            menu.Search = string.Empty;
        }
    }

    public bool RenderField(IAutoConfig config, string propertyName)
    {
        var type = config.GetType();
        var prop = type.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
        var attr = prop?.GetCustomAttributes().OfType<UIFieldAttribute>().SingleOrDefault();
        if (prop == null || attr == null)
        {
            return false;
        }

        ImGui.PushID($"{type.Name}.{propertyName}");
        var changed = DrawField(config, type, prop, attr);
        ImGui.PopID();

        pendingSave |= changed;
        if (pendingSave && !ImGui.IsAnyItemActive())
        {
            pendingSave = false;
            saver.Save();
        }

        return changed;
    }

    private bool DrawField(IAutoConfig config, Type type, PropertyInfo prop, UIFieldAttribute fieldAttr)
    {
        var requiresDisabled = false;
        if (!string.IsNullOrEmpty(fieldAttr.Requires))
        {
            var required = type.GetProperty(fieldAttr.Requires, BindingFlags.Instance | BindingFlags.Public);
            if (required?.PropertyType == typeof(bool) && required.GetValue(config) is false)
            {
                requiresDisabled = true;
            }
        }

        if (!requiresDisabled && !string.IsNullOrEmpty(fieldAttr.DisabledWhen))
        {
            var blocker = type.GetProperty(fieldAttr.DisabledWhen, BindingFlags.Instance | BindingFlags.Public);
            if (blocker?.PropertyType == typeof(bool) && blocker.GetValue(config) is true)
            {
                requiresDisabled = true;
            }
        }

        using (ImRaii.Disabled(requiresDisabled))
        {
            var (renderer, render) = GetRenderer(fieldAttr);
            return (bool)render.Invoke(renderer, [config, prop, fieldAttr, type, translator])!;
        }
    }

    public void Render()
    {
        if (pages.Count == 0)
        {
            ImGui.TextColored(Color.Red.ToRgba(), "Unable to render config");
            return;
        }

        UpdateMatches();

        var items = pages
            .Select(p => new OcelotWidgets.MenuPage(Heading(p), p.Id, p.Config.Label(translator), p.Group?.Icon ?? FontAwesomeIcon.Cog))
            .ToList();
        var texts = new OcelotWidgets.MenuTexts(
            plugin.InternalName,
            translator.T("generic.search_settings"),
            translator.T("generic.no_settings_found"),
            translator.T("generic.collapse_menu"),
            translator.T("generic.expand_menu"));
        IDalamudTextureWrap? logo = logoPath == null ? null : textures.GetFromFile(logoPath).GetWrapOrDefault();

        OcelotWidgets.SideMenu("config", items, ref current, menu, texts, logo, matches?.ToDictionary(m => m.Key, m => m.Value.Hits));
        ImGui.SameLine();

        var shown = pages.First(p => p.Id == current);
        var version = $"v{plugin.Manifest.AssemblyVersion}";
        using (var page = OcelotWidgets.Page("config", shown.Config.Label(translator), version))
        {
            if (page.Visible)
            {
                pendingSave |= RenderPage(shown);
            }
        }

        if (pendingSave && !ImGui.IsAnyItemActive())
        {
            pendingSave = false;
            saver.Save();
        }
    }

    public static Dictionary<string, (int Hits, HashSet<int>? Cards)> Match(
        IEnumerable<(string Page, int? Card, string Text)> index,
        string query)
    {
        return index
            .Where(x => x.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .GroupBy(x => x.Page)
            .ToDictionary(
                g => g.Key,
                g => (g.Count(), g.Any(x => x.Card == null) ? null : g.Select(x => x.Card!.Value).ToHashSet()));
    }

    private void UpdateMatches()
    {
        var query = menu.Search.Trim();
        if (query == matchedFor)
        {
            return;
        }

        matchedFor = query;
        matches = query.Length == 0 ? null : Match(SearchIndex(), query);
        if (matches is { Count: > 0 } && !matches.ContainsKey(current))
        {
            current = pages.First(p => matches.ContainsKey(p.Id)).Id;
        }
    }

    private IEnumerable<(string Page, int? Card, string Text)> SearchIndex()
    {
        foreach (var page in pages)
        {
            yield return (page.Id, null, page.Config.Label(translator));

            var type = page.Config.GetType();
            var cards = GetCards(type);
            for (var i = 0; i < cards.Count; i++)
            {
                if (SectionTitle(type, cards[i]) is { } title)
                {
                    yield return (page.Id, i, title);
                }

                foreach (var (prop, _) in cards[i].Fields)
                {
                    var tooltipKey = prop.GetFieldTooltipKey(type);
                    var tooltip = translator.Has(tooltipKey) ? translator.T(tooltipKey) : string.Empty;
                    yield return (page.Id, i, $"{prop.Label(type, translator)}\n{tooltip}");
                }
            }
        }
    }

    private bool RenderPage(Page page)
    {
        var type = page.Config.GetType();
        var cards = GetCards(type);
        var found = matches?.GetValueOrDefault(page.Id).Cards;

        var descriptionKey = page.Config.GetTooltipKey();
        if (found == null && translator.Has(descriptionKey))
        {
            OcelotWidgets.PageText(translator.T(descriptionKey));
        }

        // Long labels are cut off at ImGui's default control width.
        var available = ImGui.GetContentRegionAvail().X;
        var labelWidth = cards.SelectMany(c => c.Fields)
            .Where(f => f.Attr is not CheckboxAttribute)
            .Select(f => ImGui.CalcTextSize(f.Prop.Label(type, translator)).X + (f.Attr.Indent * 16f))
            .DefaultIfEmpty(0f)
            .Max();
        var room = available - labelWidth - ImGui.GetStyle().ItemInnerSpacing.X - OcelotUi.HelpMarkerWidth;
        ImGui.PushItemWidth(Math.Clamp(room, available * 0.3f, available * 0.5f));

        var dirty = false;
        for (var i = 0; i < cards.Count; i++)
        {
            if (found?.Contains(i) == false)
            {
                continue;
            }

            using (OcelotWidgets.Card(SectionTitle(type, cards[i]), found != null))
            {
                foreach (var (prop, attr) in cards[i].Fields)
                {
                    dirty |= RenderCardField(page.Config, type, prop, attr);
                }
            }
        }

        ImGui.PopItemWidth();
        return dirty;
    }

    private bool RenderCardField(IAutoConfig config, Type type, PropertyInfo prop, UIFieldAttribute attr)
    {
        ImGui.PushID(prop.Name);
        var indent = attr.Indent * 16f;
        if (indent > 0f)
        {
            ImGui.Indent(indent);
        }

        var changed = false;
        // Catch errors here, or one broken setting blanks the rest of the page.
        try
        {
            changed = DrawField(config, type, prop, attr);
        }
        catch (Exception ex)
        {
            ImGui.TextColored(Color.Red.ToRgba(), $"{prop.Name}: {(ex.InnerException ?? ex).Message}");
        }

        if (indent > 0f)
        {
            ImGui.Unindent(indent);
        }

        ImGui.PopID();
        return changed;
    }

    private string Heading(Page page)
    {
        return page.Group == null ? string.Empty : translator.T($"config_group.{page.Group.Heading ?? page.Group.Key}.label");
    }

    private string? SectionTitle(Type type, Card card)
    {
        if (string.IsNullOrEmpty(card.Section))
        {
            return null;
        }

        var key = $"config.{Snake(type)}.sections.{card.Section}";
        return translator.Has(key) ? translator.T(key) : card.Section;
    }

    private static string Snake(Type type)
    {
        return type.Name.Replace("Config", "").ToSnakeCase();
    }
}
