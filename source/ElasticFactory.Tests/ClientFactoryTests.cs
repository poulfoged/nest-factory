using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Elastic.Clients.Elasticsearch;
using ElasticFactory;
using ElasticFactory.Lifestyle;
using Shouldly;
using Xunit;

namespace ElasticFactoryTests
{
    public class ClientFactoryTests
    {
        [Fact]
        public async Task Probe_returning_false_runs_the_action()
        {
            var wasActionCalled = false;

            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .Initialize(TestClients.UniqueName("index"), i => i
                    .Probe(_ => Task.FromResult(false))
                    .Action(_ =>
                    {
                        wasActionCalled = true;
                        return Task.FromResult(true);
                    }))
                .CreateClient();

            wasActionCalled.ShouldBeTrue();
        }

        [Fact]
        public async Task Probe_returning_true_skips_the_action()
        {
            var wasActionCalled = false;

            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .Initialize(TestClients.UniqueName("index"), i => i
                    .Probe(_ => Task.FromResult(true))
                    .Action(_ =>
                    {
                        wasActionCalled = true;
                        return Task.FromResult(true);
                    }))
                .CreateClient();

            wasActionCalled.ShouldBeFalse();
        }

        [Fact]
        public async Task Initialization_status_is_shared_by_factories_using_the_static_lifestyle()
        {
            var probes = 0;
            var name = TestClients.UniqueName("shared");

            Task CreateClient() => new ClientFactory()
                .Initialize(name, i => i
                    .Probe(_ =>
                    {
                        probes++;
                        return Task.FromResult(true);
                    })
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            await CreateClient();
            await CreateClient();

            probes.ShouldBe(1);
        }

        [Fact]
        public async Task Different_cluster_urls_are_initialized_independently()
        {
            var probes = 0;
            var name = TestClients.UniqueName("multi-cluster");
            var client = TestClients.InMemory();

            Task CreateClient() => new ClientFactory()
                .ConstructUsing(() => client, TestClients.UniqueUrl())
                .Initialize(name, i => i
                    .Probe(_ =>
                    {
                        probes++;
                        return Task.FromResult(true);
                    })
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            await CreateClient();
            await CreateClient();

            probes.ShouldBe(2);
        }

        [Fact]
        public async Task Transient_lifestyle_initializes_every_instance()
        {
            var probes = 0;
            var name = TestClients.UniqueName("transient");

            await new ClientFactory()
                .Initialize(name, i => i
                    .Probe(_ =>
                    {
                        probes++;
                        return Task.FromResult(true);
                    })
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .Initialize(name, i => i
                    .Probe(_ =>
                    {
                        probes++;
                        return Task.FromResult(true);
                    })
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            probes.ShouldBe(2);
        }

        [Fact]
        public async Task Null_lifestyle_probes_for_every_client()
        {
            var probes = 0;

            var factory = new ClientFactory()
                .InitializationLifeStyle(new NullLifeStyle())
                .Initialize(TestClients.UniqueName("null"), i => i
                    .Probe(_ =>
                    {
                        probes++;
                        return Task.FromResult(true);
                    })
                    .Action(_ => Task.FromResult(true)));

            await factory.CreateClient();
            await factory.CreateClient();

            probes.ShouldBe(2);
        }

        [Fact]
        public async Task Concurrent_callers_probe_only_once_and_wait_for_the_first()
        {
            var probes = 0;
            var probeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseProbe = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var lifestyle = new TransientLifestyle();
            var name = TestClients.UniqueName("concurrent");
            var client = TestClients.InMemory();
            var url = TestClients.UniqueUrl();

            Task CreateClient() => new ClientFactory()
                .InitializationLifeStyle(lifestyle)
                .ConstructUsing(() => client, url)
                .Initialize(name, i => i
                    .Probe(async _ =>
                    {
                        Interlocked.Increment(ref probes);
                        probeStarted.TrySetResult(true);
                        await releaseProbe.Task;
                        return true;
                    })
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            var callers = Enumerable.Range(0, 20).Select(_ => Task.Run(CreateClient)).ToArray();

            await probeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Task.Delay(100);
            probes.ShouldBe(1);

            releaseProbe.SetResult(true);
            await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(10));

            probes.ShouldBe(1);
        }

        [Fact]
        public async Task Probe_failures_are_wrapped_in_UnableToProbeException()
        {
            var factory = new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .Initialize(TestClients.UniqueName("probe-failure"), i => i
                    .Probe(_ => Task.FromException<bool>(new InvalidOperationException("network down")))
                    .Action(_ => Task.FromResult(true)));

            var exception = await Should.ThrowAsync<UnableToProbeException>(() => factory.CreateClient());

            exception.InnerException.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe("network down");
        }

        [Fact]
        public async Task Failed_initializations_are_not_cached()
        {
            var attempts = 0;

            var factory = new ClientFactory()
                .ConstructUsing(() => TestClients.InMemory(), TestClients.UniqueUrl())
                .Initialize("index", i => i
                    .Probe(_ =>
                    {
                        attempts++;
                        return Task.FromException<bool>(new InvalidOperationException("not yet"));
                    })
                    .Action(_ => Task.FromResult(true)));

            await Should.ThrowAsync<UnableToProbeException>(() => factory.CreateClient());
            await Should.ThrowAsync<UnableToProbeException>(() => factory.CreateClient());

            attempts.ShouldBe(2);
        }

        [Fact]
        public async Task Action_returning_false_fails_the_initialization()
        {
            var factory = new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .Initialize(TestClients.UniqueName("action-failure"), i => i
                    .Probe(_ => Task.FromResult(false))
                    .Action(_ => Task.FromResult(false)));

            var exception = await Should.ThrowAsync<UnableToExecuteActionException>(() => factory.CreateClient());

            exception.Message.ShouldContain("Result was false");
        }

        [Fact]
        public async Task Waiting_callers_observe_an_initialization_failure()
        {
            var releaseProbe = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var probeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var lifestyle = new TransientLifestyle();
            var name = TestClients.UniqueName("waiter-failure");

            Func<ElasticsearchClient, Task<bool>> failingProbe = async _ =>
            {
                probeStarted.TrySetResult(true);
                await releaseProbe.Task;
                throw new InvalidOperationException("cluster unavailable");
            };

            Task CreateClient() => new ClientFactory()
                .InitializationLifeStyle(lifestyle)
                .Initialize(name, i => i
                    .Probe(failingProbe)
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            var first = Task.Run(CreateClient);
            await probeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

            var second = Task.Run(CreateClient);
            await Task.Delay(100);

            releaseProbe.SetResult(true);

            await Should.ThrowAsync<UnableToProbeException>(() => first);
            await Should.ThrowAsync<UnableToProbeException>(() => second);
        }

        [Fact]
        public async Task Logging_is_disabled_by_default()
        {
            var messages = new List<string>();

            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .LogTo((format, _) => messages.Add(format))
                .Initialize(TestClients.UniqueName("logging-off"), i => i
                    .Probe(_ => Task.FromResult(true))
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            messages.ShouldBeEmpty();
        }

        [Fact]
        public async Task Logging_writes_when_enabled()
        {
            var messages = new List<string>();

            await new ClientFactory()
                .InitializationLifeStyle(new TransientLifestyle())
                .EnableInfoLogging()
                .LogTo((format, _) => messages.Add(format))
                .Initialize(TestClients.UniqueName("logging-on"), i => i
                    .Probe(_ => Task.FromResult(true))
                    .Action(_ => Task.FromResult(true)))
                .CreateClient();

            messages.ShouldNotBeEmpty();
            messages.ShouldContain(format => format.Contains("init-steps"));
        }

        [Fact]
        public async Task Cancellation_stops_waiting_for_an_in_flight_initialization()
        {
            var lifestyle = new TransientLifestyle();
            var name = TestClients.UniqueName("cancellation");
            var probeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseProbe = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            Task CreateClient(CancellationToken cancellationToken) => new ClientFactory()
                .InitializationLifeStyle(lifestyle)
                .Initialize(name, i => i
                    .Probe(async _ =>
                    {
                        probeStarted.TrySetResult(true);
                        await releaseProbe.Task;
                        return true;
                    })
                    .Action(_ => Task.FromResult(true)))
                .CreateClient(cancellationToken);

            var first = Task.Run(() => CreateClient(CancellationToken.None));
            await probeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

            using var cancellation = new CancellationTokenSource();
            var second = Task.Run(() => CreateClient(cancellation.Token));
            await Task.Delay(100);

            cancellation.Cancel();

            await Should.ThrowAsync<OperationCanceledException>(() => second);

            releaseProbe.SetResult(true);
            await first.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }
}
