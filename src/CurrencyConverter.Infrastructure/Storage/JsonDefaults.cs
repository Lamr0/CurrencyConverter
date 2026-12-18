using System.Text.Json;

namespace CurrencyConverter.Infrastructure.Storage;

internal static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
