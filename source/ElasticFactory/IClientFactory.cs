using System;
using System.Threading;
using System.Threading.Tasks;
using Elastic.Clients.Elasticsearch;
using ElasticFactory.Lifestyle;

namespace ElasticFactory
{
    /// <summary>
    /// Provides a factory for creating <see cref="ElasticsearchClient"/> instances.
    /// </summary>
    public interface IClientFactory
    {
        /// <summary>
        /// Creates a client, running every registered initialization step first.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait for an initialization already in progress.</param>
        /// <returns>Newly created client with all initializations completed</returns>
        Task<ElasticsearchClient> CreateClient(CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Adds an initializer to the client factory
        /// </summary>
        /// <param name="name">Name of the initializer, used to store the status</param>
        /// <param name="func">Initialization functions</param>
        /// <returns>Factory for chaining</returns>
        IClientFactory Initialize(string name, Func<IInitializer, IInitializer> func);

        /// <summary>
        /// Changes the lifestyle used for storing initialization status
        /// </summary>
        /// <param name="lifestyle">New lifestyle</param>
        /// <returns>Factory for chaining</returns>
        IClientFactory InitializationLifeStyle(ILifestyle lifestyle);

        /// <summary>
        /// Changes the logger; the process is logged to this logger when info logging is enabled
        /// </summary>
        /// <param name="logger">Logger receiving a format string and its arguments</param>
        /// <returns>Factory for chaining</returns>
        IClientFactory LogTo(Action<string, object[]> logger);

        /// <summary>
        /// Runs the client configurators handed to the factory constructor. Legacy companion to
        /// <see cref="Discover"/>, kept for parity with nest-factory 6.x.
        /// </summary>
        /// <returns>Factory for chaining</returns>
        IClientFactory Inject();

        /// <summary>
        /// Loads <see cref="IClientConfigurator"/> and <see cref="IConnectionSettingsConfigurator"/>
        /// implementations from the named assemblies and runs them. Legacy feature kept for parity
        /// with nest-factory 6.x; prefer constructor injection.
        /// </summary>
        /// <param name="assemblyNames">Names of the assemblies to scan</param>
        /// <returns>Factory for chaining</returns>
        IClientFactory Discover(params string[] assemblyNames);

        /// <summary>
        /// Creates clients from the supplied settings. The cluster key separates initialization
        /// status when one process talks to multiple clusters.
        /// </summary>
        /// <param name="settings">Settings used to construct the client</param>
        /// <param name="clusterKey">
        /// Stable key identifying the cluster. Defaults to the URL of the last
        /// <see cref="ConstructUsing(Func{ElasticsearchClient}, Uri)"/> call, or <c>http://localhost:9200/</c>.
        /// </param>
        /// <returns>Factory for chaining</returns>
        IClientFactory UseSettings(ElasticsearchClientSettings settings, string? clusterKey = null);

        /// <summary>
        /// Allows custom functionality to be added when creating the actual client
        /// </summary>
        /// <param name="func">Function for constructing the <see cref="ElasticsearchClient"/></param>
        /// <returns>Factory for chaining</returns>
        [Obsolete("Use ConstructUsing(func, url) or UseSettings(settings, clusterKey). The url/key is used to distinguish multiple clusters in a single setup")]
        IClientFactory ConstructUsing(Func<ElasticsearchClient> func);

        /// <summary>
        /// Allows custom functionality to be added when creating the actual client; the url should
        /// be provided so initializations can be distinguished per cluster
        /// </summary>
        /// <param name="func">Function for constructing the <see cref="ElasticsearchClient"/></param>
        /// <param name="url">Used url, providing the lifestyle key in case of multiple clusters</param>
        /// <returns>Factory for chaining</returns>
        IClientFactory ConstructUsing(Func<ElasticsearchClient> func, Uri url);

        /// <summary>
        /// Creates clients from the supplied settings, after running every
        /// <see cref="IConnectionSettingsConfigurator"/> against those settings.
        /// </summary>
        /// <param name="settings">Settings passed to the configurators and the constructor</param>
        /// <param name="func">Function for constructing the <see cref="ElasticsearchClient"/></param>
        /// <param name="url">Used url, providing the lifestyle key in case of multiple clusters</param>
        /// <returns>Factory for chaining</returns>
        IClientFactory ConstructUsing(ElasticsearchClientSettings settings, Func<ElasticsearchClientSettings, ElasticsearchClient> func, Uri url);

        /// <summary>
        /// Enables informational logging
        /// </summary>
        /// <returns>Factory for chaining</returns>
        IClientFactory EnableInfoLogging();
    }
}
