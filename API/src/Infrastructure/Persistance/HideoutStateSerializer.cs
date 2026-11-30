using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectX.Application.Common.Interfaces;
using ProjectX.Domain.Inventory;
using ProjectX.Infrastructure.Persistance.Configurations;

namespace ProjectX.Infrastructure.Persistance;

public sealed class HideoutStateSerializer : IHideoutStateSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new InventoryStateConverter() }
    };

    public T Deserialize<T>(string json) where T : class
    {
        return JsonSerializer.Deserialize<T>(json, Options)
            ?? throw new JsonException($"Hideout state for {typeof(T).Name} must not be null.");
    }

    public string Serialize<T>(T state) where T : class => JsonSerializer.Serialize(state, Options);

    private sealed class InventoryStateConverter : JsonConverter<InventoryState>
    {
        public override InventoryState Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);

            return CharacterInventoryConfiguration.Deserialize(document.RootElement.GetRawText());
        }

        public override void Write(Utf8JsonWriter writer, InventoryState value, JsonSerializerOptions options) =>
            writer.WriteRawValue(CharacterInventoryConfiguration.Serialize(value));
    }
}
