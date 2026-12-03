using System.Text.Json;
using System.Text.Json.Serialization;

namespace FrenchTax.Rules.Values;

internal sealed class ProgressiveScaleConverter : JsonConverter<ProgressiveScale>
{
    public override ProgressiveScale Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var brackets = JsonSerializer.Deserialize<List<ScaleBracket>>(ref reader, options)
            ?? throw new JsonException("A progressive scale must be a non-empty array of brackets.");
        return new ProgressiveScale(brackets);
    }

    public override void Write(Utf8JsonWriter writer, ProgressiveScale value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Brackets, options);
}
