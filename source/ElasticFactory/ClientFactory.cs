using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Elastic.Clients.Elasticsearch;
using Elastic.Transport.Products.Elasticsearch;
using ElasticFactory.Lifestyle;
using DocumentExistsResponse = Elastic.Clients.Elasticsearch.ExistsResponse;
using IndexExistsResponse = Elastic.Clients.Elasticsearch.IndexManagement.ExistsResponse;

namespace ElasticFactory
{
    /// <summary>
    /// Creates <see cref="ElasticsearchClient"/> instances and guarantees that every registered
    /// initialization step has completed before a client is handed out.
    /// </summary>
    public class ClientFactory : IClientFactory
    {
        private readonly IClientConfigurator[] _clientConfigurators;
        private readonly IDictionary<string, Initializer> _initializers =
            new Dictionary<string, Initializer>(StringComparer.InvariantCultureIgnoreCase);

        private Func<ElasticsearchClient>? _clientConstructor;
        private Func<ElasticsearchClientSettings, ElasticsearchClient>? _clientConstructorWithSettings;
        private IConnectionSettingsConfigurator[] _connectionConfigurators;
        private ILifestyle _lifeStyle = new StaticLifestyle();
        private Action<string, object[]> _logger = (format, args) => Trace.WriteLine(string.Format(format, args));
        private bool _infoLoggingEnabled;
        private Uri _url = new Uri("http://localhost:9200");
        private string? _clusterKey;
        private ElasticsearchClientSettings? _settings;

        /// <summary>
        /// Creates a factory
        /// </summary>
        /// <param name="clientConfigurators">Configurators that register initialization steps</param>
        /// <param name="connectionSettingsConfigurators">Configurators that adjust the client settings</param>
        public ClientFactory(
            IEnumerable<IClientConfigurator>? clientConfigurators = null,
            IEnumerable<IConnectionSettingsConfigurator>? connectionSettingsConfigurators = null)
        {
            _clientConfigurators = clientConfigurators?.ToArray() ?? Array.Empty<IClientConfigurator>();
            _connectionConfigurators = connectionSettingsConfigurators?.ToArray() ?? Array.Empty<IConnectionSettingsConfigurator>();
        }

        /// <summary>
        /// Creates a client, running every registered initialization step first.
        /// </summary>
        /// <param name="cancellationToken">Cancels the wait for an initialization already in progress.</param>
        public async Task<ElasticsearchClient> CreateClient(CancellationToken cancellationToken = default(CancellationToken))
        {
            Info("Running {0} init-steps, statuses are stored in {1}", _initializers.Count, _lifeStyle.GetType().Name);

            var client = CreateClientInstance();

            foreach (var initializer in _initializers)
                await RunInitializer(initializer, client, cancellationToken).ConfigureAwait(false);

            return client;
        }

        /// <inheritdoc />
        public IClientFactory Initialize(string name, Func<IInitializer, IInitializer> func)
        {
            Info("Adding {0}", name);

            if (!(func(new Initializer(name)) is Initializer initializer))
                throw new ArgumentException(
                    "The initializer factory must return the IInitializer it is given, so the factory can execute it.",
                    nameof(func));

            _initializers.Add(name, initializer);
            return this;
        }

        /// <inheritdoc />
        public IClientFactory InitializationLifeStyle(ILifestyle lifestyle)
        {
            _lifeStyle = lifestyle ?? throw new ArgumentNullException(nameof(lifestyle));
            return this;
        }

        /// <inheritdoc />
        public IClientFactory LogTo(Action<string, object[]> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            return this;
        }

        /// <inheritdoc />
        public IClientFactory EnableInfoLogging()
        {
            _infoLoggingEnabled = true;
            return this;
        }

        /// <inheritdoc />
        public IClientFactory Inject()
        {
            if (!_lifeStyle.TryAdd("_discovery", new ManualResetEvent(false)))
            {
                _lifeStyle.TryGet<ManualResetEvent>("_discovery")?.WaitOne();
                foreach (var configurator in _lifeStyle.TryGet<IClientConfigurator[]>("_configurators") ?? Array.Empty<IClientConfigurator>())
                    configurator.Configure(this);
                _connectionConfigurators = _lifeStyle.TryGet<IConnectionSettingsConfigurator[]>("_connectionConfigurators") ?? Array.Empty<IConnectionSettingsConfigurator>();
                return this;
            }

            _lifeStyle.TryAdd("_connectionConfigurators", _connectionConfigurators);
            _lifeStyle.TryAdd("_configurators", _clientConfigurators);

            try
            {
                foreach (var configurator in _clientConfigurators)
                    configurator.Configure(this);
            }
            finally
            {
                _lifeStyle.TryGet<ManualResetEvent>("_discovery")?.Set();
            }

            return this;
        }

        /// <inheritdoc />
        public IClientFactory Discover(params string[] assemblyNames)
        {
            if (assemblyNames == null || assemblyNames.Length == 0)
                return this;

            if (!_lifeStyle.TryAdd("_discovery", new ManualResetEvent(false)))
            {
                _lifeStyle.TryGet<ManualResetEvent>("_discovery")?.WaitOne();
                foreach (var configurator in _lifeStyle.TryGet<IClientConfigurator[]>("_configurators") ?? Array.Empty<IClientConfigurator>())
                    configurator.Configure(this);
                _connectionConfigurators = _lifeStyle.TryGet<IConnectionSettingsConfigurator[]>("_connectionConfigurators") ?? Array.Empty<IConnectionSettingsConfigurator>();
                return this;
            }

            var assemblies = assemblyNames.Select(Assembly.Load).ToArray();

            var clientConfigurators = assemblies
                .SelectMany(assembly => assembly.GetTypes())
                .Where(IsConcreteImplementationOf<IClientConfigurator>)
                .Select(type => (IClientConfigurator)Activator.CreateInstance(type)!)
                .ToArray();

            _connectionConfigurators = assemblies
                .SelectMany(assembly => assembly.GetTypes())
                .Where(IsConcreteImplementationOf<IConnectionSettingsConfigurator>)
                .Select(type => (IConnectionSettingsConfigurator)Activator.CreateInstance(type)!)
                .ToArray();

            _lifeStyle.TryAdd("_connectionConfigurators", _connectionConfigurators);
            _lifeStyle.TryAdd("_configurators", clientConfigurators);

            try
            {
                foreach (var configurator in clientConfigurators)
                    configurator.Configure(this);
            }
            finally
            {
                _lifeStyle.TryGet<ManualResetEvent>("_discovery")?.Set();
            }

            return this;
        }

        /// <inheritdoc />
        public IClientFactory UseSettings(ElasticsearchClientSettings settings, string? clusterKey = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _clientConstructorWithSettings ??= clientSettings => new ElasticsearchClient(clientSettings);

            if (!string.IsNullOrEmpty(clusterKey))
                _clusterKey = clusterKey;

            return this;
        }

        /// <inheritdoc />
        [Obsolete("Use ConstructUsing(func, url) or UseSettings(settings, clusterKey). The url/key is used to distinguish multiple clusters in a single setup")]
        public IClientFactory ConstructUsing(Func<ElasticsearchClient> func)
        {
            _clientConstructor = func ?? throw new ArgumentNullException(nameof(func));
            return this;
        }

        /// <inheritdoc />
        public IClientFactory ConstructUsing(Func<ElasticsearchClient> func, Uri url)
        {
            _clientConstructor = func ?? throw new ArgumentNullException(nameof(func));
            _url = url ?? throw new ArgumentNullException(nameof(url));
            _clusterKey = null;
            return this;
        }

        /// <inheritdoc />
        public IClientFactory ConstructUsing(
            ElasticsearchClientSettings settings,
            Func<ElasticsearchClientSettings, ElasticsearchClient> func,
            Uri url)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _clientConstructorWithSettings = func ?? throw new ArgumentNullException(nameof(func));
            _url = url ?? throw new ArgumentNullException(nameof(url));
            _clusterKey = null;
            return this;
        }

        private string ClusterKey => _clusterKey ?? _url.ToString();

        private ElasticsearchClient CreateClientInstance()
        {
            if (_clientConstructorWithSettings == null)
                return _clientConstructor?.Invoke() ?? new ElasticsearchClient();

            var settings = _settings
                ?? throw new InvalidOperationException("Settings must be supplied when a settings-based client constructor is registered.");

            foreach (var configurator in _connectionConfigurators)
                configurator.Configure(settings);

            return _clientConstructorWithSettings(settings);
        }

        private async Task RunInitializer(KeyValuePair<string, Initializer> initializer, ElasticsearchClient client, CancellationToken cancellationToken)
        {
            var localKey = string.Format("{0}%{1}", ClusterKey, initializer.Key);

            Info("** Initializing {0} **", localKey);

            var status = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

            if (!_lifeStyle.TryAdd(localKey, status))
            {
                Info("Internal status ok for {0} - waiting", localKey);

                var existing = _lifeStyle.TryGet<TaskCompletionSource<object?>>(localKey);
                if (existing != null)
                    await AwaitWithCancellation(existing.Task, cancellationToken).ConfigureAwait(false);

                return;
            }

            try
            {
                bool result;
                try
                {
                    result = await initializer.Value.ProbeFunc(client).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    throw new UnableToProbeException("Probe-function for " + localKey + " failed to execute.", exception);
                }

                Info("Checking external status for {0} was {1}", localKey, result);

                if (!result)
                {
                    Info("Initializing for {0}", localKey);
                    await initializer.Value.ActionFunc(client).ConfigureAwait(false);
                }

                Info("External status for {0} was ok - storing internally", localKey);
                status.TrySetResult(null);
            }
            catch (Exception exception)
            {
                // Do not leave a failed initialization cached: surface the failure to everyone
                // waiting on it and let the next CreateClient retry the probe.
                status.TrySetException(exception);
                _lifeStyle.TryRemove<TaskCompletionSource<object?>>(localKey);
                throw;
            }
        }

        private static async Task AwaitWithCancellation(Task task, CancellationToken cancellationToken)
        {
            if (!cancellationToken.CanBeCanceled || task.IsCompleted)
            {
                await task.ConfigureAwait(false);
                return;
            }

            var cancellation = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancellationToken.Register(state => ((TaskCompletionSource<object?>)state!).TrySetResult(null), cancellation))
                await Task.WhenAny(task, cancellation.Task).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            await task.ConfigureAwait(false);
        }

        private static bool IsConcreteImplementationOf<T>(Type type) =>
            type.IsClass && !type.IsAbstract && !type.IsInterface && typeof(T).IsAssignableFrom(type);

        private void Info(string format, params object[] args)
        {
            if (_infoLoggingEnabled)
                _logger(format, args);
        }

        private sealed class Initializer : IInitializer
        {
            private readonly string _name;

            public Initializer(string name) => _name = name;

            public Func<ElasticsearchClient, Task<bool>> ProbeFunc { get; private set; } = _ => Task.FromResult(false);

            public Func<ElasticsearchClient, Task> ActionFunc { get; private set; } = _ => Task.CompletedTask;

            public IInitializer Probe(Func<ElasticsearchClient, Task<bool>> probeFunc)
            {
                ProbeFunc = probeFunc ?? throw new ArgumentNullException(nameof(probeFunc));
                return this;
            }

            public IInitializer Probe(Func<ElasticsearchClient, Task<IndexExistsResponse>> probeFunc)
            {
                if (probeFunc == null) throw new ArgumentNullException(nameof(probeFunc));

                ProbeFunc = async client => (await probeFunc(client).ConfigureAwait(false)).Exists;
                return this;
            }

            public IInitializer Probe(Func<ElasticsearchClient, Task<DocumentExistsResponse>> probeFunc)
            {
                if (probeFunc == null) throw new ArgumentNullException(nameof(probeFunc));

                ProbeFunc = async client => (await probeFunc(client).ConfigureAwait(false)).Exists;
                return this;
            }

            public IInitializer Action(Func<ElasticsearchClient, Task<bool>> actionFunc)
            {
                if (actionFunc == null) throw new ArgumentNullException(nameof(actionFunc));

                ActionFunc = async client =>
                {
                    if (!await actionFunc(client).ConfigureAwait(false))
                        throw new UnableToExecuteActionException($"Action-function for {_name} failed. Result was false");
                };

                return this;
            }

            public IInitializer Action<TResponse>(Func<ElasticsearchClient, Task<TResponse>> actionFunc)
                where TResponse : ElasticsearchResponse
            {
                if (actionFunc == null) throw new ArgumentNullException(nameof(actionFunc));

                ActionFunc = async client =>
                {
                    var response = await actionFunc(client).ConfigureAwait(false);

                    if (response != null && response.IsValidResponse)
                        return;

                    var message = $"Action-function for {_name} failed. {response?.ElasticsearchServerError?.Error?.Reason}";
                    var originalException = response?.ApiCallDetails?.OriginalException;

                    if (originalException != null)
                        throw new UnableToExecuteActionException(message, originalException);

                    throw new UnableToExecuteActionException(message);
                };

                return this;
            }
        }
    }
}
