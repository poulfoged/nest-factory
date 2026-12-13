namespace ElasticFactory.Lifestyle
{
    /// <summary>
    /// Maintains the state of initializations against Elasticsearch
    /// </summary>
    public interface ILifestyle
    {
        /// <summary>
        /// Gets the stored item for a key, or <c>default</c> when the key is unknown
        /// </summary>
        /// <param name="key">Key of the initialization</param>
        /// <returns>The stored item, or <c>default</c></returns>
        T TryGet<T>(string key);

        /// <summary>
        /// Stores an item unless the key is already taken
        /// </summary>
        /// <param name="key">Key of the item</param>
        /// <param name="value">Item to store</param>
        /// <returns><c>true</c> when this caller stored the item</returns>
        bool TryAdd<T>(string key, T value);

        /// <summary>
        /// Removes a stored item. Used to retry an initialization that failed.
        /// </summary>
        /// <param name="key">Key of the item</param>
        /// <returns><c>true</c> when an item was removed</returns>
        bool TryRemove<T>(string key);
    }
}
