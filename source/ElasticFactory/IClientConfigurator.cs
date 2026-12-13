namespace ElasticFactory
{
    /// <summary>
    /// Implemented by feature slices that add initialization steps to the factory
    /// </summary>
    public interface IClientConfigurator
    {
        void Configure(IClientFactory factory);
    }
}
