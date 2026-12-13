using NestClientFactory;
using NestClientFactory.Lifestyle;
using Shouldly;
using Xunit;

namespace NestClientFactoryTests;

/// <summary>
/// Behaviour tests for the frozen nest-factory 6.x package. These do not talk to Elasticsearch:
/// the client is constructed but never used for requests.
/// </summary>
public class ClientFactoryTests
{
    private static ClientFactory Factory() =>
        new(Enumerable.Empty<IClientConfigurator>(), Enumerable.Empty<IConnectionSettingsConfigurator>());

    private static string UniqueName(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Probe_returning_false_runs_the_action()
    {
        var actionCalled = false;

        await Factory()
            .InitializationLifeStyle(new TransientLifestyle())
            .Initialize(UniqueName("index"), i => i
                .Probe(_ => Task.FromResult(false))
                .Action(async _ =>
                {
                    await Task.Yield();
                    actionCalled = true;
                    return true;
                }))
            .CreateClient();

        actionCalled.ShouldBeTrue();
    }

    [Fact]
    public async Task Probe_returning_true_skips_the_action()
    {
        var actionCalled = false;

        await Factory()
            .InitializationLifeStyle(new TransientLifestyle())
            .Initialize(UniqueName("index"), i => i
                .Probe(_ => Task.FromResult(true))
                .Action(async _ =>
                {
                    await Task.Yield();
                    actionCalled = true;
                    return true;
                }))
            .CreateClient();

        actionCalled.ShouldBeFalse();
    }

    [Fact]
    public async Task Two_clients_on_different_servers_are_both_initialized()
    {
        var probes = 0;
        var name = UniqueName("multi-server");

        Task CreateClient(string server) => Factory()
            .ConstructUsing(() => new Nest.ElasticClient(), new Uri(server))
            .Initialize(name, i => i
                .Probe(_ =>
                {
                    Interlocked.Increment(ref probes);
                    return Task.FromResult(true);
                })
                .Action(_ => Task.FromResult(true)))
            .CreateClient();

        await CreateClient("http://server-1");
        await CreateClient("http://server-2");

        probes.ShouldBe(2);
    }

    [Fact]
    public async Task Static_lifestyle_caches_across_factory_instances()
    {
        var probes = 0;
        var name = UniqueName("static");

        Task CreateClient() => Factory()
            .Initialize(name, i => i
                .Probe(_ =>
                {
                    Interlocked.Increment(ref probes);
                    return Task.FromResult(true);
                })
                .Action(_ => Task.FromResult(true)))
            .CreateClient();

        await CreateClient();
        await CreateClient();

        probes.ShouldBe(1);
    }

    [Fact]
    public async Task Transient_lifestyle_probes_every_instance()
    {
        var probes = 0;
        var name = UniqueName("transient");

        await Factory()
            .Initialize(name, i => i
                .Probe(_ =>
                {
                    Interlocked.Increment(ref probes);
                    return Task.FromResult(true);
                })
                .Action(_ => Task.FromResult(true)))
            .CreateClient();

        await Factory()
            .InitializationLifeStyle(new TransientLifestyle())
            .Initialize(name, i => i
                .Probe(_ =>
                {
                    Interlocked.Increment(ref probes);
                    return Task.FromResult(true);
                })
                .Action(_ => Task.FromResult(true)))
            .CreateClient();

        probes.ShouldBe(2);
    }

    [Fact]
    public async Task Concurrent_factories_execute_the_probe_once()
    {
        var probes = 0;
        var lifestyle = new TransientLifestyle();
        var name = UniqueName("concurrent-probe");

        Task CreateClient() => Factory()
            .InitializationLifeStyle(lifestyle)
            .Initialize(name, i => i
                .Probe(async _ =>
                {
                    Interlocked.Increment(ref probes);
                    await Task.Delay(50);
                    return true;
                })
                .Action(_ => Task.FromResult(true)))
            .CreateClient();

        var callers = Enumerable.Range(0, 20).Select(_ => Task.Run(CreateClient)).ToArray();

        await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(10));

        probes.ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_callers_wait_for_the_first_initialization()
    {
        var lifestyle = new TransientLifestyle();
        var name = UniqueName("waiters");
        var probeStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseProbe = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task CreateClient() => Factory()
            .InitializationLifeStyle(lifestyle)
            .Initialize(name, i => i
                .Probe(async _ =>
                {
                    probeStarted.TrySetResult(true);
                    await releaseProbe.Task;
                    return false;
                })
                .Action(_ => Task.FromResult(true)))
            .CreateClient();

        var first = Task.Run(CreateClient);
        await probeStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var waiting = Enumerable.Range(0, 20).Select(_ => Task.Run(CreateClient)).ToArray();
        await Task.Delay(200);

        waiting.Any(caller => caller.IsCompleted).ShouldBeFalse();

        releaseProbe.SetResult(true);

        await Task.WhenAll(waiting).WaitAsync(TimeSpan.FromSeconds(10));
        await first.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
