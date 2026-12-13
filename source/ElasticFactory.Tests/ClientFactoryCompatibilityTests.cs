using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Elastic.Clients.Elasticsearch;
using ElasticFactory;
using ElasticFactory.Lifestyle;
using Shouldly;
using Xunit;

namespace ElasticFactoryTests
{
    public class ClientFactoryCompatibilityTests
    {
        [Fact]
        public async Task Response_action_succeeds_on_a_valid_response()
        {
            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .ConstructUsing(TestClients.InMemorySettings(), settings => new ElasticsearchClient(settings), TestClients.UniqueUrl())
                .Initialize(TestClients.UniqueName("create-index"), i => i
                    .Probe(_ => Task.FromResult(false))
                    .Action(client => client.Indices.CreateAsync("short-urls-v1")))
                .CreateClient();
        }

        [Fact]
        public async Task Response_action_throws_on_an_invalid_response()
        {
            var settings = TestClients.InMemorySettings(500, TestClients.ServerError);

            var factory = new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .UseSettings(settings, TestClients.UniqueName("cluster"))
                .Initialize(TestClients.UniqueName("create-index-failure"), i => i
                    .Probe(_ => Task.FromResult(false))
                    .Action(client => client.Indices.CreateAsync("short-urls-v1")));

            var exception = await Should.ThrowAsync<UnableToExecuteActionException>(() => factory.CreateClient());

            exception.Message.ShouldContain("boom");
            exception.InnerException.ShouldNotBeNull();
        }

        [Fact]
        public async Task Exists_probe_skips_the_action_when_the_index_exists()
        {
            var actionCalls = 0;

            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .UseSettings(TestClients.InMemorySettings(), TestClients.UniqueName("cluster"))
                .Initialize(TestClients.UniqueName("exists"), i => i
                    .Probe(client => client.Indices.ExistsAsync("short-urls-v1"))
                    .Action(_ =>
                    {
                        actionCalls++;
                        return Task.FromResult(true);
                    }))
                .CreateClient();

            actionCalls.ShouldBe(0);
        }

        [Fact]
        public async Task Exists_probe_runs_the_action_when_the_index_is_missing()
        {
            var actionCalls = 0;

            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .UseSettings(TestClients.InMemorySettings(404, body: "{}"), TestClients.UniqueName("cluster"))
                .Initialize(TestClients.UniqueName("missing"), i => i
                    .Probe(client => client.Indices.ExistsAsync("short-urls-v1"))
                    .Action(_ =>
                    {
                        actionCalls++;
                        return Task.FromResult(true);
                    }))
                .CreateClient();

            actionCalls.ShouldBe(1);
        }

        [Fact]
        public async Task Settings_configurators_run_before_the_client_is_constructed()
        {
            var settings = TestClients.InMemorySettings();
            var order = new List<string>();
            var configurator = new DelegatingSettingsConfigurator(s =>
            {
                order.Add("configure");
                s.DefaultIndex("configured-index");
            });
            ElasticsearchClientSettings? captured = null;

            await new ClientFactory(connectionSettingsConfigurators: new[] { configurator })
                .ConstructUsing(
                    settings,
                    capturedSettings =>
                    {
                        order.Add("construct");
                        captured = capturedSettings;
                        return TestClients.InMemory();
                    },
                    TestClients.UniqueUrl())
                .CreateClient();

            captured.ShouldBeSameAs(settings);
            ((IElasticsearchClientSettings)settings).DefaultIndex.ShouldBe("configured-index");
            order.ShouldBe(new[] { "configure", "construct" });
        }

        [Fact]
        public async Task Inject_runs_the_configurators_handed_to_the_constructor()
        {
            var runs = 0;
            var name = TestClients.UniqueName("inject");
            var configurator = new DelegatingClientConfigurator(factory =>
            {
                runs++;
                factory.Initialize(name, i => i
                    .Probe(_ => Task.FromResult(true))
                    .Action(_ => Task.FromResult(true)));
            });

            await new ClientFactory(new[] { configurator })
                .InitializationLifeStyle(new StaticLifestyle())
                .Inject()
                .CreateClient();

            runs.ShouldBe(1);
        }

        [Fact]
        public void Initialize_rejects_an_initializer_it_cannot_execute()
        {
            var factory = new ClientFactory();

            Should.Throw<ArgumentException>(() => factory.Initialize("foreign", _ => new ForeignInitializer()));
        }

        private sealed class DelegatingSettingsConfigurator : IConnectionSettingsConfigurator
        {
            private readonly Action<ElasticsearchClientSettings> _configure;

            public DelegatingSettingsConfigurator(Action<ElasticsearchClientSettings> configure) => _configure = configure;

            public void Configure(ElasticsearchClientSettings settings) => _configure(settings);
        }

        private sealed class DelegatingClientConfigurator : IClientConfigurator
        {
            private readonly Action<IClientFactory> _configure;

            public DelegatingClientConfigurator(Action<IClientFactory> configure) => _configure = configure;

            public void Configure(IClientFactory factory) => _configure(factory);
        }

        private sealed class ForeignInitializer : IInitializer
        {
            public IInitializer Probe(Func<ElasticsearchClient, Task<bool>> probeFunc) => this;

            public IInitializer Probe(Func<ElasticsearchClient, Task<Elastic.Clients.Elasticsearch.IndexManagement.ExistsResponse>> probeFunc) => this;

            public IInitializer Probe(Func<ElasticsearchClient, Task<Elastic.Clients.Elasticsearch.ExistsResponse>> probeFunc) => this;

            public IInitializer Action(Func<ElasticsearchClient, Task<bool>> actionFunc) => this;

            public IInitializer Action<TResponse>(Func<ElasticsearchClient, Task<TResponse>> actionFunc)
                where TResponse : Elastic.Transport.Products.Elasticsearch.ElasticsearchResponse => this;
        }
    }
}
