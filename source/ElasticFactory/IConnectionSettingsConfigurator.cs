using Elastic.Clients.Elasticsearch;

namespace ElasticFactory
{
    /// <summary>
    /// Implemented by feature slices that configure the client settings. The name is kept from
    /// nest-factory 6.x so existing configurators only need their parameter type updated.
    /// </summary>
    public interface IConnectionSettingsConfigurator
    {
        void Configure(ElasticsearchClientSettings settings);
    }

    /// <summary>
    /// Preferred name for <see cref="IConnectionSettingsConfigurator"/>.
    /// </summary>
    public interface IClientSettingsConfigurator : IConnectionSettingsConfigurator
    {
    }
}
