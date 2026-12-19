using System.Reflection;
using Genesis;
using Ocelot.Config.Fields;
using Ocelot.Extensions;
using Ocelot.Services.Translation;

namespace Ocelot.Config.Renderers;

public sealed class IntRangeRenderer : IFieldRenderer<IntRangeAttribute>
{
    public bool Render(object target, PropertyInfo prop, IntRangeAttribute attr, Type owner, ITranslator translator)
    {
        if (prop.PropertyType != typeof(int))
        {
            throw new InvalidOperationException(
                $"[IntRange] can only be used on int properties. {prop.DeclaringType?.Name}.{prop.Name} is {prop.PropertyType.Name}.");
        }

        var value = (int)(prop.GetValue(target) ?? 0);

        var changed = Widgets.NumberRow(
            prop.Label(owner, translator),
            ref value,
            attr.Min,
            attr.Max,
            attr.Max - attr.Min >= 1000 ? 100 : 1,
            help: prop.Help(owner, translator),
            disabledHelp: prop.DisabledHelp(owner, translator));

        if (changed)
        {
            prop.SetValue(target, value);
        }

        return changed;
    }
}
