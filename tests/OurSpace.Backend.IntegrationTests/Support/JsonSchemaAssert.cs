using System.Globalization;
using System.Text.Json;

namespace OurSpace.Backend.IntegrationTests;

/// <summary>
/// Small JSON Schema subset validator for repository contract fixtures. Supports the keywords used by the
/// social-graph event schemas: type (single or array), const, enum, required, properties,
/// additionalProperties: false, items, minLength, maxLength, minimum, maximum and uuid/date-time formats.
/// </summary>
internal static class JsonSchemaAssert
{
    public static void Validate(JsonElement schema, JsonElement instance, string path = "$")
    {
        if (schema.TryGetProperty("const", out var constant) && !JsonEquals(constant, instance))
            throw new InvalidOperationException($"{path}: expected constant {constant.GetRawText()}, got {instance.GetRawText()}.");

        if (schema.TryGetProperty("enum", out var allowed) &&
            !allowed.EnumerateArray().Any(value => JsonEquals(value, instance)))
            throw new InvalidOperationException($"{path}: value {instance.GetRawText()} is not in the allowed enum.");

        if (schema.TryGetProperty("type", out var type))
        {
            var types = type.ValueKind == JsonValueKind.Array
                ? type.EnumerateArray().Select(item => item.GetString()!).ToArray()
                : [type.GetString()!];
            if (!types.Any(candidate => MatchesType(instance, candidate)))
                throw new InvalidOperationException($"{path}: expected type {string.Join(" or ", types)}, got {instance.ValueKind}.");
        }

        if (instance.ValueKind == JsonValueKind.String)
        {
            var value = instance.GetString()!;
            if (schema.TryGetProperty("minLength", out var minLength) && value.Length < minLength.GetInt32())
                throw new InvalidOperationException($"{path}: string is shorter than {minLength.GetInt32()} characters.");
            if (schema.TryGetProperty("maxLength", out var maxLength) && value.Length > maxLength.GetInt32())
                throw new InvalidOperationException($"{path}: string is longer than {maxLength.GetInt32()} characters.");
            if (schema.TryGetProperty("format", out var format))
            {
                if (format.GetString() == "uuid" && !Guid.TryParse(value, out _))
                    throw new InvalidOperationException($"{path}: '{value}' is not a UUID.");
                if (format.GetString() == "date-time" &&
                    !DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
                    throw new InvalidOperationException($"{path}: '{value}' is not a UTC date-time.");
            }
        }

        if (instance.ValueKind == JsonValueKind.Number)
        {
            var number = instance.GetDouble();
            if (schema.TryGetProperty("minimum", out var minimum) && number < minimum.GetDouble())
                throw new InvalidOperationException($"{path}: {number} is below the minimum {minimum.GetDouble()}.");
            if (schema.TryGetProperty("maximum", out var maximum) && number > maximum.GetDouble())
                throw new InvalidOperationException($"{path}: {number} is above the maximum {maximum.GetDouble()}.");
        }

        if (instance.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var itemSchema))
        {
            var index = 0;
            foreach (var item in instance.EnumerateArray())
                Validate(itemSchema, item, $"{path}[{index++}]");
        }

        if (instance.ValueKind != JsonValueKind.Object) return;
        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray().Select(item => item.GetString()!))
            {
                if (!instance.TryGetProperty(name, out _))
                    throw new InvalidOperationException($"{path}: required property '{name}' is missing.");
            }
        }

        var properties = schema.TryGetProperty("properties", out var propertySchemas) ? propertySchemas : default;
        var rejectUnknown = schema.TryGetProperty("additionalProperties", out var additional) &&
            additional.ValueKind == JsonValueKind.False;
        foreach (var property in instance.EnumerateObject())
        {
            if (properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty(property.Name, out var propertySchema))
                Validate(propertySchema, property.Value, $"{path}.{property.Name}");
            else if (rejectUnknown)
                throw new InvalidOperationException($"{path}: unexpected property '{property.Name}'.");
        }
    }

    private static bool MatchesType(JsonElement value, string type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => false,
    };

    private static bool JsonEquals(JsonElement left, JsonElement right) =>
        left.ValueKind == right.ValueKind && left.GetRawText() == right.GetRawText();
}
