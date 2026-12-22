using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NamePlaceThing.Recovery
{
    // Explicit owner exports use detached JSON values; no type names or private-field reflection.
    public static class RecoveryJson
    {
        #region Detached data
        public static JObject Capture(object value) => JObject.FromObject(value);
        public static T Read<T>(JObject state, string name)
        {
            if (state == null || !state.TryGetValue(name, out var token))
                throw new ArgumentException("Missing recovery field: " + name);
            return token.ToObject<T>();
        }
        public static void Replace<TKey, TValue>(Dictionary<TKey, TValue> destination, Dictionary<TKey, TValue> source)
        {
            destination.Clear();
            foreach (var pair in source) destination.Add(pair.Key, pair.Value);
        }
        #endregion
    }
}
