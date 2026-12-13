using System;
using System.Collections.Generic;
using System.Text;
using Elastic.Clients.Elasticsearch;
using Elastic.Transport;

namespace ElasticFactoryTests
{
    internal static class TestClients
    {
        public const string SuccessfulCreateIndex = "{\"acknowledged\":true}";

        public const string ServerError =
            "{\"error\":{\"type\":\"index_creation_exception\",\"reason\":\"boom\"},\"status\":500}";

        /// <summary>
        /// Creates settings whose transport answers every request with the supplied response,
        /// without touching the network.
        /// </summary>
        public static ElasticsearchClientSettings InMemorySettings(int statusCode = 200, string body = SuccessfulCreateIndex)
        {
            var headers = new Dictionary<string, IEnumerable<string>>
            {
                // Required, or the client rejects the fake server during its product check.
                ["x-elastic-product"] = new[] { "Elasticsearch" }
            };

            var invoker = new InMemoryRequestInvoker(
                Encoding.UTF8.GetBytes(body),
                statusCode,
                exception: null!,
                contentType: "application/json",
                headers: headers);

            return new ElasticsearchClientSettings(invoker);
        }

        public static ElasticsearchClient InMemory(int statusCode = 200, string body = SuccessfulCreateIndex) =>
            new(InMemorySettings(statusCode, body));

        public static string UniqueName(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N");

        public static Uri UniqueUrl(string host = "cluster") => new Uri($"http://{host}-{Guid.NewGuid():N}:9200");
    }
}
