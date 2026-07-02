using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Roomi.Models;

public class GameRuleSetJsonConverter : JsonConverter<GameRuleSet>
{
    public override bool CanWrite => false;

    public override GameRuleSet? ReadJson(
        JsonReader reader,
        Type objectType,
        GameRuleSet? existingValue,
        bool hasExistingValue,
        JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.String)
        {
            var legacyText = reader.Value?.ToString() ?? string.Empty;
            return new GameRuleSet
            {
                CustomRules = string.IsNullOrWhiteSpace(legacyText)
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string> { ["legacyRulesText"] = legacyText }
            };
        }

        if (reader.TokenType == JsonToken.Null)
        {
            return new GameRuleSet();
        }

        var obj = JObject.Load(reader);
        return obj.ToObject<GameRuleSet>() ?? new GameRuleSet();
    }

    public override void WriteJson(JsonWriter writer, GameRuleSet? value, JsonSerializer serializer)
    {
        throw new NotSupportedException("This converter is read-only.");
    }
}
