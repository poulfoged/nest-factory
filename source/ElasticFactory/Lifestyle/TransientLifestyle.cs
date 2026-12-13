using System.Collections.Concurrent;

namespace ElasticFactory.Lifestyle;

/// <summary>
/// A lifestyle where each registration follows the lifecycle of this object
/// </summary>
public class TransientLifestyle : ILifestyle
{
    private readonly ConcurrentDictionary<string, object> _initializationStatus =
        new(StringComparer.InvariantCultureIgnoreCase);

    public T TryGet<T>(string key) =>
        _initializationStatus.TryGetValue(key, out var value) ? (T)value : default!;

    public bool TryAdd<T>(string key, T value) => _initializationStatus.TryAdd(key, value!);

    public bool TryRemove<T>(string key) => _initializationStatus.TryRemove(key, out _);
}
