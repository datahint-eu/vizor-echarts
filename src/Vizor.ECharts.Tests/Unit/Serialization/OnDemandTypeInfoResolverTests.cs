using System.Text.Json.Serialization.Metadata;
using Vizor.ECharts.Tests.TestFixtures;

namespace Vizor.ECharts.Tests.Unit.Serialization;

[TestClass]
public class OnDemandTypeInfoResolverTests
{
    private static JsonSerializerOptions CreateOptions(params JsonConverter[] converters)
    {
        return new TestChart().GetUncachedSerializerOptions(converters);
    }

    private static void AssertSameAsDefaultResolver(ChartOptions options, params JsonConverter[] converters)
    {
        var serializerOptions = CreateOptions(converters);
        var defaultOptions = new JsonSerializerOptions(serializerOptions) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

        Assert.AreEqual(JsonSerializer.Serialize(options, defaultOptions), JsonSerializer.Serialize(options, serializerOptions));
    }

    [TestMethod]
    public void PreparesOnlyTypesInUse()
    {
        var serializerOptions = CreateOptions();
        var resolver = new RecordingResolver(serializerOptions.TypeInfoResolver!);

        JsonSerializer.Serialize(ChartOptionsBuilder.GaugeChart(), new JsonSerializerOptions(serializerOptions) { TypeInfoResolver = resolver });

        Assert.Contains(typeof(GaugeSeries), resolver.Types);
        Assert.DoesNotContain(typeof(LineSeries), resolver.Types);
        Assert.DoesNotContain(typeof(Title), resolver.Types);
    }

    [TestMethod]
    public void WritesSameJsonAsDefaultResolver()
    {
        AssertSameAsDefaultResolver(ChartOptionsBuilder.LineChartBasic());
        AssertSameAsDefaultResolver(ChartOptionsBuilder.BarChartMultipleSeries());
        AssertSameAsDefaultResolver(ChartOptionsBuilder.ScatterChartWithVisualMap());
        AssertSameAsDefaultResolver(ChartOptionsBuilder.PieChartWithLabel());
        AssertSameAsDefaultResolver(ChartOptionsBuilder.GaugeChart());
        AssertSameAsDefaultResolver(ChartOptionsBuilder.RadarChart());
        AssertSameAsDefaultResolver(ChartOptionsBuilder.CandlestickChart());
    }

    [TestMethod]
    public void WritesSameJsonForSeriesAndOptionsInsideObjectData()
    {
        AssertSameAsDefaultResolver(new ChartOptions
        {
            Dataset = new()
            {
                Source = new object?[] { new BarSeries { Name = "bar" }, new List<ISeries> { new LineSeries() }, new Title { Text = "title" }, new { Value = 1 }, null }
            }
        });
    }

    [TestMethod]
    public void WritesSameJsonForNullSeries()
    {
        AssertSameAsDefaultResolver(new ChartOptions { Series = new List<ISeries> { null!, new LineSeries { Name = "line" } } });
    }

    [TestMethod]
    public void WritesDeclaredTypeForDerivedOptions()
    {
        var options = new ChartOptions { Title = new CustomTitle { Text = "title", Extra = "extra" } };

        AssertSameAsDefaultResolver(options);
        Assert.DoesNotContain("extra", JsonSerializer.Serialize(options, CreateOptions()));
    }

    [TestMethod]
    public void UsesCustomConverters()
    {
        var options = new ChartOptions { Title = new() { Text = "title" }, Series = new List<ISeries> { new LineSeries() } };

        AssertSameAsDefaultResolver(options, new FixedTextConverter<Title>("custom title"));
        AssertSameAsDefaultResolver(options, new FixedTextConverter<List<ISeries>>("custom series"));
        Assert.Contains("custom title", JsonSerializer.Serialize(options, CreateOptions(new FixedTextConverter<Title>("custom title"))));
        Assert.Contains("custom series", JsonSerializer.Serialize(options, CreateOptions(new FixedTextConverter<List<ISeries>>("custom series"))));
    }

    [TestMethod]
    public void ThrowsForUnknownSeriesType()
    {
        var options = new ChartOptions { Series = new List<ISeries> { new CustomLineSeries() } };

        Assert.ThrowsExactly<NotSupportedException>(() => JsonSerializer.Serialize(options, CreateOptions()));
    }

    private sealed class CustomTitle : Title
    {
        public string? Extra { get; set; }
    }

    private sealed class CustomLineSeries : LineSeries
    {
    }

    private sealed class FixedTextConverter<T> : JsonConverter<T>
    {
        private readonly string text;

        public FixedTextConverter(string text)
        {
            this.text = text;
        }

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotImplementedException();
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(text);
        }
    }

    private sealed class RecordingResolver : IJsonTypeInfoResolver
    {
        private readonly IJsonTypeInfoResolver resolver;

        public RecordingResolver(IJsonTypeInfoResolver resolver)
        {
            this.resolver = resolver;
        }

        public List<Type> Types { get; } = new();

        public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
        {
            Types.Add(type);
            return resolver.GetTypeInfo(type, options);
        }
    }
}
