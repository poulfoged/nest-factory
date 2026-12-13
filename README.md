![](https://raw.githubusercontent.com/poulfoged/nest-factory/master/logo-large.png)

[![ci](https://github.com/poulfoged/nest-factory/actions/workflows/ci.yml/badge.svg)](https://github.com/poulfoged/nest-factory/actions/workflows/ci.yml)
[![elastic-factory](https://img.shields.io/nuget/v/elastic-factory.svg?label=elastic-factory)](https://www.nuget.org/packages/elastic-factory)
[![nest-factory](https://img.shields.io/nuget/v/nest-factory.svg?label=nest-factory)](https://www.nuget.org/packages/nest-factory)

# Elasticsearch Client Factory

A factory that makes sure indices, mappings and aliases exist before you get an Elasticsearch client.
When connecting to Elasticsearch you sometimes want all indices, mappings and aliases to be in place
before the first query runs. This library probes for them, creates what is missing, and blocks
concurrent callers until the first initialization has completed.

The repository hosts two packages:

| Package | Version | Client | Status |
|---|---|---|---|
| `elastic-factory` | 8.x | `Elastic.Clients.Elasticsearch` 8.x | Active |
| `nest-factory` | 6.x | `NEST` 6.x | Frozen at 6.0.3 |

The major version follows the client major, the way `nest-factory` 6.x followed NEST 6.
`nest-factory` is not deprecated, but it will not receive new features. If you run Elasticsearch 6.x
(or target .NET Framework 4.6.1), stay on `nest-factory` 6.x. A process uses one of the two packages,
never both.

## elastic-factory

### Install

`PM> Install-Package elastic-factory`

Targets `net10.0` and pulls in `Elastic.Clients.Elasticsearch` 8.x. .NET 8 and 9 are out of support,
so the package does not target them; an application that cannot move to .NET 10 stays on the
`nest-factory` 6.x line.

### What the factory does

- Executes every registered initialization step before returning a client.
- Probes first and only runs the action when the probe says something is missing.
- Stores initialization status for the lifetime of the process (customizable).
- Makes concurrent callers wait for the first initialization instead of probing again.
- Holds no state itself: the default `StaticLifestyle` uses a static dictionary, so factories can be
  created and discarded at will.

### Simple usage

```csharp
using Elastic.Clients.Elasticsearch;
using Elastic.Transport;
using ElasticFactory;

var settings = new ElasticsearchClientSettings(new StaticNodePool(new[]
{
    new Uri("http://172.22.22.10:9200"),
    new Uri("http://172.22.22.11:9200")
}));

var client = await new ClientFactory()
    .UseSettings(settings, clusterKey: "lnx-primary")
    .CreateClient();
```

### Initialization steps

Each step has a name (used to store its status), a probe and an action. The probe returns whether
the action can be skipped. Probes and actions can return a `bool` or any Elasticsearch response; an
invalid response fails the initialization with `UnableToExecuteActionException`.

```csharp
var client = await new ClientFactory()
    .UseSettings(settings, clusterKey: "lnx-primary")
    .EnableInfoLogging()
    .LogTo((format, args) => Trace.WriteLine(string.Format(format, args)))
    .InitializationLifeStyle(new StaticLifestyle())
    .Initialize("short-url-index", i => i
        .Probe(c => c.Indices.ExistsAsync("short-urls-v1"))
        .Action(c => c.Indices.CreateAsync("short-urls-v1", d => d
            .Aliases(a => a.Add("short-urls"))
            .Mappings(m => m.Properties(p => p
                .Keyword(k => k.Code))))))
    .CreateClient();
```

Feature slices can register their own steps through `IClientConfigurator`, and adjust the shared
settings through `IConnectionSettingsConfigurator` (or its alias `IClientSettingsConfigurator`):

```csharp
public sealed class ShortUrlConfigurator : IClientConfigurator, IClientSettingsConfigurator
{
    public void Configure(ElasticsearchClientSettings settings) =>
        settings.DefaultMappingFor<ShortUrl>(m => m.IndexName("short-urls"));

    public void Configure(IClientFactory factory) =>
        factory.Initialize("short-url-index", i => i
            .Probe(c => c.Indices.ExistsAsync("short-urls-v1"))
            .Action(c => c.Indices.CreateAsync("short-urls-v1")));
}
```

```csharp
var client = await new ClientFactory(clientConfigurators, settingsConfigurators)
    .UseSettings(settings, clusterKey: "lnx-primary")
    .Inject()
    .CreateClient();
```

### Constructing the client yourself

```csharp
var client = await new ClientFactory(configurators, settingsConfigurators)
    .ConstructUsing(settings, s => new ElasticsearchClient(s), new Uri("http://localhost:9200"))
    .CreateClient();
```

The `Uri` (or the `clusterKey` passed to `UseSettings`) separates initialization status when one
process talks to multiple clusters. When neither is given, the key is `http://localhost:9200/`.

### Logging

Logging is off by default. Enable it and optionally replace the logger (arguments match
`string.Format`):

```csharp
var client = await new ClientFactory()
    .EnableInfoLogging()
    .LogTo((format, args) => Trace.WriteLine(string.Format(format, args)))
    .CreateClient();
```

### Lifestyle

- `StaticLifestyle` (default) stores status in a static dictionary shared by the process.
- `TransientLifestyle` stores status per factory instance.
- `NullLifeStyle` stores nothing, so every client creation probes and initializes.

A failed probe or action is not cached: callers waiting on it receive the exception, and the next
`CreateClient` retries.

### Migrating from nest-factory

The shape of the API is unchanged; only the client and settings types differ:

| nest-factory 6.x | elastic-factory 8.x |
|---|---|
| `namespace NestClientFactory` | `namespace ElasticFactory` |
| `Nest.IElasticClient` | `Elastic.Clients.Elasticsearch.ElasticsearchClient` |
| `Nest.ConnectionSettings` | `Elastic.Clients.Elasticsearch.ElasticsearchClientSettings` |
| `IConnectionSettingsConfigurator.Configure(ConnectionSettings)` | `IConnectionSettingsConfigurator.Configure(ElasticsearchClientSettings)` |
| `ConstructUsing(ConnectionSettings, Func<...>, Uri)` | `ConstructUsing(ElasticsearchClientSettings, Func<...>, Uri)` |
| `Probe(Func<IElasticClient, Task<IExistsResponse>>)` | `Probe(Func<ElasticsearchClient, Task<ExistsResponse>>)` (index or document) |
| `Action(Func<IElasticClient, Task<ICreateIndexResponse>>)` | `Action(Func<ElasticsearchClient, Task<TResponse>>)` |
| `Discover(params string[])` | unchanged (legacy, prefer `Inject`) |

`DefaultMappingFor<T>` exists in the 8.x client, so settings configurators usually keep their bodies.
If code stores the old interface type, add a file-level alias:

```csharp
using IElasticClient = Elastic.Clients.Elasticsearch.ElasticsearchClient;
```

For unit tests, construct the client with `InMemoryRequestInvoker`; there is no client interface to
mock.

## nest-factory (NEST 6)

Frozen at 6.0.3. Use it for Elasticsearch 6.x clusters and for .NET Framework projects.

### Install

`PM> Install-Package nest-factory`

### This factory will

- Ensure a minimum number of requests.
- Store the state of initialization for the duration of the current process (can be customized).
- Perform all initialization before an `IElasticClient` is returned.
- Ensure that subsequent requests for clients are halted until initial initialization has occurred.
- Not contain any state - the default `ILifestyle`-manager uses a static dictionary internally, so
  factories can be created and destroyed at will.

### Simple usage

```csharp
var client = await new ClientFactory()
    .CreateClient();
```

### Initialization steps

```csharp
var elasticClient = await new ClientFactory()
    .ConstructUsing(() => new ElasticClient())
    .EnableInfoLogging()
    .LogTo((format, args) => Trace.WriteLine(string.Format(format, args)))
    .InitializationLifeStyle(new StaticLifestyle())
    .Initialize("my-index", i => i
        .Probe(async client => await client.IndexExistsAsync(Indices.Index("test_index")))
        .Action(async client => await client.CreateIndexAsync("test_index")))
    .Initialize("my-mapping", i => i
        .Probe(async client => await client.GetMappingAsync<dynamic>(m => m.Index("test_index").Type("my-type")))
        .Action(async client => await client.MapAsync<dynamic>(m => m.Index("test_index").Type("my-type").Properties(p => p.String(s => s.Name("hello"))))))
    .Initialize("my-alias", i => i
        .Probe(async client => await client.AliasExistsAsync(a => a.Name("test_read")))
        .Action(async client => await client.AliasAsync(a => a.Add(b => b.Alias("test_read").Index("test_index")))))
    .CreateClient();
```

### Configure factory method

The client defaults to `new ElasticClient()`. The address of the server should be passed in - this
enables the factory to keep track of initialization against multiple clusters within a single process:

```csharp
var serverAddress = new Uri("http://localhost:9200");

var elasticClient = await new ClientFactory()
    .ConstructUsing(() => new ElasticClient(new ConnectionSettings(serverAddress).EnableTrace()), serverAddress)
    .CreateClient();
```

### Requirements

.NET Framework 4.5.1 (or `netstandard2.0`) and NEST 6.x.

## Building and testing

```bash
dotnet build "source/Nest Client Factory.sln"
dotnet test "source/Nest Client Factory.sln" -c Release
dotnet pack source/ElasticFactory/ElasticFactory.csproj -c Release -o artifacts
```

Both test projects use xUnit v3 with the Microsoft.Testing.Platform runner; `global.json` opts this
repository into the .NET 10 `dotnet test` experience. The `NestClientFactoryTests` project covers the
frozen 6.x package and runs against NEST 6 on .NET 10 — it constructs clients but never talks to a
cluster.

See [RELEASING.md](RELEASING.md) for how packages are published.

## License

MIT.
