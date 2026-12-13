using System;
using System.Collections.Concurrent;

namespace ElasticFactory.Lifestyle
{
    /// <summary>
    /// A lifestyle that stores its status in a static dictionary, shared by every factory in the process
    /// </summary>
    public class StaticLifestyle : ILifestyle
    {
        private static readonly ConcurrentDictionary<string, object> InitializationStatus =
            new ConcurrentDictionary<string, object>(StringComparer.InvariantCultureIgnoreCase);

        public T TryGet<T>(string key)
        {
            return InitializationStatus.TryGetValue(key, out var value) ? (T)value : default!;
        }

        public bool TryAdd<T>(string key, T value) => InitializationStatus.TryAdd(key, value!);

        public bool TryRemove<T>(string key) => InitializationStatus.TryRemove(key, out _);
    }
}
