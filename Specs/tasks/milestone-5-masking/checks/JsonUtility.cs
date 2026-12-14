using System.Text.Json;

namespace UnityEngine
{
    // Field-based serializer for the standalone checks. Unity transport requires play-mode validation.
    internal static class JsonUtility
    {
        private static readonly JsonSerializerOptions _options = new() { IncludeFields = true };

        public static string ToJson(object value) => JsonSerializer.Serialize(value, _options);
        public static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json, _options);
    }
}
