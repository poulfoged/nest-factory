using System;
using System.Threading.Tasks;
using Elastic.Clients.Elasticsearch;
using Elastic.Transport.Products.Elasticsearch;
using DocumentExistsResponse = Elastic.Clients.Elasticsearch.ExistsResponse;
using IndexExistsResponse = Elastic.Clients.Elasticsearch.IndexManagement.ExistsResponse;

namespace ElasticFactory
{
    /// <summary>
    /// Interface for chaining initializations to the client factory
    /// </summary>
    public interface IInitializer
    {
        /// <summary>
        /// Tests a condition against Elasticsearch; return <c>true</c> when the action can be skipped
        /// </summary>
        /// <param name="probeFunc">Function to execute</param>
        /// <returns>Initializer for chaining</returns>
        IInitializer Probe(Func<ElasticsearchClient, Task<bool>> probeFunc);

        /// <summary>
        /// Tests whether an index exists; the action is skipped when it does
        /// </summary>
        /// <param name="probeFunc">Function to execute</param>
        /// <returns>Initializer for chaining</returns>
        IInitializer Probe(Func<ElasticsearchClient, Task<IndexExistsResponse>> probeFunc);

        /// <summary>
        /// Tests whether a document exists; the action is skipped when it does
        /// </summary>
        /// <param name="probeFunc">Function to execute</param>
        /// <returns>Initializer for chaining</returns>
        IInitializer Probe(Func<ElasticsearchClient, Task<DocumentExistsResponse>> probeFunc);

        /// <summary>
        /// Executes an action against Elasticsearch; a <c>false</c> result fails the initialization
        /// </summary>
        /// <param name="actionFunc">Function to execute</param>
        /// <returns>Initializer for chaining</returns>
        IInitializer Action(Func<ElasticsearchClient, Task<bool>> actionFunc);

        /// <summary>
        /// Executes an action against Elasticsearch; an invalid response fails the initialization
        /// </summary>
        /// <typeparam name="TResponse">Elasticsearch response type, for example <c>CreateIndexResponse</c></typeparam>
        /// <param name="actionFunc">Function to execute</param>
        /// <returns>Initializer for chaining</returns>
        IInitializer Action<TResponse>(Func<ElasticsearchClient, Task<TResponse>> actionFunc)
            where TResponse : ElasticsearchResponse;
    }
}
