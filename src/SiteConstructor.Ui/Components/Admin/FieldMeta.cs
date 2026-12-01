using System.Collections;
using System.Reflection;
using SiteConstructor.Web.Blocks;

namespace SiteConstructor.Web.Components.Admin;

/// <summary>Описание поля формы: свойство класса настроек и его [Field].</summary>
public sealed record FieldMeta(PropertyInfo Prop, FieldAttribute Attr)
{
    private static readonly Dictionary<Type, IReadOnlyList<FieldMeta>> Cache = [];

    public static IReadOnlyList<FieldMeta> Of(Type type)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(type, out var list)) return list;
            list = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => (p, a: p.GetCustomAttribute<FieldAttribute>()))
                .Where(x => x.a is not null && x.p.CanWrite)
                .Select(x => new FieldMeta(x.p, x.a!))
                .ToList();
            Cache[type] = list;
            return list;
        }
    }

    public object? Get(object target) => Prop.GetValue(target);
    public void Set(object target, object? value) => Prop.SetValue(target, value);

    public bool IsStringList => Prop.PropertyType == typeof(List<string>);
    public bool IsObjectList => Prop.PropertyType.IsGenericType && Prop.PropertyType.GetGenericTypeDefinition() == typeof(List<>) && !IsStringList;
    public Type? ItemType => IsObjectList ? Prop.PropertyType.GetGenericArguments()[0] : null;

    /// <summary>Подпись элемента списка в свёрнутом виде: первое непустое текстовое поле.</summary>
    public static string Caption(object item)
    {
        foreach (var f in Of(item.GetType()))
        {
            if (f.Prop.PropertyType == typeof(string) && f.Attr.Kind is not (FieldKind.Icon or FieldKind.Image or FieldKind.Link or FieldKind.Color)
                && f.Get(item) is string s && !string.IsNullOrWhiteSpace(s))
                return s.Length > 70 ? s[..70] + "…" : s;
        }
        return "";
    }

    public static IList? AsList(object? value) => value as IList;

    /// <summary>Глубокая копия через JSON — для «Дублировать».</summary>
    public static object DeepCopy(object item) =>
        System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(item, item.GetType(), BlockTypes.Json), item.GetType(), BlockTypes.Json)!;

    public static IEnumerable<(object Value, string Label)> EnumOptions(Type enumType) =>
        Enum.GetValues(enumType).Cast<object>().Select(v =>
            (v, enumType.GetField(v.ToString()!)?.GetCustomAttribute<OptionAttribute>()?.Label ?? v.ToString()!));
}
