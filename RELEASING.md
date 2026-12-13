# Releasing

Two NuGet packages are published from this repository:

| Package | Project | Status |
|---|---|---|
| `elastic-factory` | `source/ElasticFactory` | Active |
| `nest-factory` | `source/NestClientFactory` | Frozen at 6.0.3 |

Releases are built and pushed by GitHub Actions (`.github/workflows/ci.yml`). Pushes to `master` and
pull requests only build and test; pushing a tag named `v<version>` publishes.

## One-time setup

1. The `nest-factory` package ID belongs to the account that already publishes it. Use an API key for
   that account.
2. `elastic-factory` is currently unclaimed on nuget.org (verified 2026-12: the package does not
   exist). The first successful push claims the ID. Use an API key for the account that should own it.
   If the two packages must share an owner, use the same account for both.
3. Store the key as a repository secret:

   ```bash
   gh secret set NUGET_API_KEY
   ```

   The key only needs the *Push new packages and package versions* scope.
4. Optional hardening: switch CI to [NuGet trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing)
   (OIDC) and drop the long-lived secret. That requires adding a trusted publishing policy for this
   repository on nuget.org and changing the publish step to obtain a short-lived key.

## Versioning

- `elastic-factory` follows semver. Pre-1.0 releases are prereleases (`1.0.0-alpha.1`).
- `nest-factory` stays at 6.0.3. Do not publish 7.x/8.x under that ID: consumers on NEST 6 would be
  upgraded into a package that no longer compiles.
- The version in `source/ElasticFactory/ElasticFactory.csproj` is the default. A `v*` tag overrides it.

## Release a version

1. Update `<Version>` in `source/ElasticFactory/ElasticFactory.csproj` (optional when tagging).
2. Land the change on `master` and let CI go green.
3. Tag and push:

   ```bash
   git tag v1.0.0-alpha.1
   git push origin v1.0.0-alpha.1
   ```

CI then:

- restores and builds the whole solution in `Release`,
- runs the `ElasticFactory.Tests` suite,
- packs `elastic-factory` with `PackageVersion` taken from the tag,
- uploads `artifacts/elastic-factory.<version>.nupkg` and `.snupkg` as a workflow artifact,
- pushes both to nuget.org with `--skip-duplicate`.

If the push fails because the version exists, publish a new version; NuGet versions are immutable.

## Manual release

```bash
dotnet pack source/ElasticFactory/ElasticFactory.csproj -c Release -o artifacts
dotnet nuget push artifacts/elastic-factory.*.nupkg \
  --api-key "$NUGET_API_KEY" \
  --source https://api.nuget.org/v3/index.json \
  --skip-duplicate
dotnet nuget push artifacts/elastic-factory.*.snupkg \
  --api-key "$NUGET_API_KEY" \
  --source https://api.nuget.org/v3/index.json \
  --skip-duplicate
```

## Verify the package

```bash
unzip -l artifacts/elastic-factory.*.nupkg
```

Expected contents: `lib/netstandard2.0/ElasticFactory.dll`, `lib/net8.0/ElasticFactory.dll`,
`lib/*/ElasticFactory.xml`, `README.md`, `logo.png`, and the nuspec describing the
`Elastic.Clients.Elasticsearch` dependency.

Consume a prerelease from a scratch project:

```bash
dotnet add package elastic-factory --prerelease
```

## First release for lnx

`lnx` is the first consumer. Publish `1.0.0-alpha.1`, let lnx pin it, verify index initialization
against Elasticsearch 8.18.2 (an integration test lives in the lnx repository), then publish `1.0.0`
and switch lnx off the prerelease.

In the meantime lnx can consume a locally packed build:

```bash
dotnet pack source/ElasticFactory/ElasticFactory.csproj -c Release -o ~/nuget-local
dotnet nuget add source ~/nuget-local --name local-elastic-factory
```
