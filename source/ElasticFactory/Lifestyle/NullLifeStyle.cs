namespace ElasticFactory.Lifestyle
{
    /// <summary>
    /// A lifestyle that does not store anything, so every initialization runs for every client
    /// </summary>
    public class NullLifeStyle : ILifestyle
    {
        public T TryGet<T>(string key) => default!;

        public bool TryAdd<T>(string key, T value) => true;

        public bool TryRemove<T>(string key) => false;
    }
}
