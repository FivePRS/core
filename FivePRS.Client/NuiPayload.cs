using System.Collections.Generic;
using System.Linq;

namespace FivePRS.Client
{
    public static class NuiPayload
    {
        public static IDictionary<string, object> Map(object? value) =>
            Normalize(value) as IDictionary<string, object> ?? new Dictionary<string, object>();

        public static object? Normalize(object? value) => value switch
        {
            IDictionary<string, object> map => map.ToDictionary(entry => entry.Key, entry => Normalize(entry.Value)!),
            IDictionary<object, object> map => map.ToDictionary(entry => entry.Key?.ToString() ?? string.Empty, entry => Normalize(entry.Value)!),
            object[] items => items.Select(Normalize).ToList(),
            _ => value,
        };
    }
}
