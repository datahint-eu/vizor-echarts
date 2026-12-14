using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Vizor.ECharts.Internal;

/// <summary>
/// Prepares the JSON metadata of an option type when the first value of that type is written.
///
/// By default, System.Text.Json prepares the metadata of a type together with all types that are reachable from it.
/// Every option and series type is reachable from ChartOptions, so the first chart had to wait for all of them.
/// </summary>
internal sealed class OnDemandTypeInfoResolver : DefaultJsonTypeInfoResolver
{
    public override JsonTypeInfo GetTypeInfo(Type type, JsonSerializerOptions options)
    {
        var typeInfo = base.GetTypeInfo(type, options);

        if (typeInfo.Kind != JsonTypeInfoKind.Object || type.Assembly != typeof(ChartOptions).Assembly)
            return typeInfo;

        for (int i = 0; i < typeInfo.Properties.Count; ++i)
        {
            var property = typeInfo.Properties[i];
            if (property.Get != null && property.CustomConverter == null && ContainsOptionType(property.PropertyType))
                typeInfo.Properties[i] = CreateOnDemandProperty(typeInfo, property);
        }

        return typeInfo;
    }

    private static bool ContainsOptionType(Type type)
    {
        return type.Assembly == typeof(ChartOptions).Assembly || type.GetGenericArguments().Any(ContainsOptionType);
    }

    private static JsonPropertyInfo CreateOnDemandProperty(JsonTypeInfo typeInfo, JsonPropertyInfo property)
    {
        // declared as object: the metadata of the declared type of a property is always prepared together with its parent
        var onDemandProperty = typeInfo.CreateJsonPropertyInfo(typeof(object), property.Name);
        onDemandProperty.Get = property.Get;
        onDemandProperty.Set = property.Set;
        onDemandProperty.Order = property.Order;
        onDemandProperty.CustomConverter = property.PropertyType == typeof(List<ISeries>) && !HasSeriesConverter(typeInfo.Options)
            ? new SeriesListConverter()
            : new DeclaredTypeConverter(property.PropertyType);
        return onDemandProperty;
    }

    private static bool HasSeriesConverter(JsonSerializerOptions options)
    {
        return options.Converters.Any(c => c.CanConvert(typeof(List<ISeries>)) || c.CanConvert(typeof(ISeries)));
    }

    /// <summary>
    /// Writes the value of a property as the declared type of that property.
    /// </summary>
    private class DeclaredTypeConverter : JsonConverter<object>
    {
        private readonly Type declaredType;
        private JsonTypeInfo? typeInfo;

        public DeclaredTypeConverter(Type declaredType)
        {
            this.declaredType = declaredType;
        }

        public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return JsonSerializer.Deserialize(ref reader, declaredType, options);
        }

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            typeInfo ??= options.GetTypeInfo(declaredType);
            JsonSerializer.Serialize(writer, value, typeInfo);
        }
    }

    /// <summary>
    /// Writes each series with metadata of ISeries that only contains the [JsonDerivedType] of that series,
    /// because the metadata of all derived types is always prepared together with ISeries.
    /// </summary>
    private sealed class SeriesListConverter : DeclaredTypeConverter
    {
        private static readonly DefaultJsonTypeInfoResolver defaultResolver = new();
        private readonly ConcurrentDictionary<Type, JsonTypeInfo> typeInfos = new();

        public SeriesListConverter()
            : base(typeof(List<ISeries>))
        {
        }

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var series in (List<ISeries>)value)
            {
                if (series == null)
                    writer.WriteNullValue();
                else
                    JsonSerializer.Serialize(writer, series, typeInfos.GetOrAdd(series.GetType(), type => CreateTypeInfo(type, options)));
            }
            writer.WriteEndArray();
        }

        private static JsonTypeInfo CreateTypeInfo(Type seriesType, JsonSerializerOptions options)
        {
            var typeInfo = defaultResolver.GetTypeInfo(typeof(ISeries), options);
            var derivedTypes = typeInfo.PolymorphismOptions!.DerivedTypes;

            // an unknown series type keeps all derived types: System.Text.Json throws the exception that explains it
            var derivedType = derivedTypes.FirstOrDefault(t => t.DerivedType == seriesType);
            if (derivedType.DerivedType != null)
            {
                derivedTypes.Clear();
                derivedTypes.Add(derivedType);
            }

            return typeInfo;
        }
    }
}
