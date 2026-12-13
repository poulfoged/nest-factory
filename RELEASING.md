# Releasing

Two NuGet packages are published from this repository:

| Package | Project | Status |
|---|---|---|
| `elastic-factory` | `source/ElasticFactory` | Active, 8.x |
| `nest-factory` | `source/NestClientFactory` | Frozen at 6.0.3 |

Releases are built and pushed by GitHub Actions (`.github/workflows/ci.yml`). Pushes to `master` and
pull requests only build and test; pushing a tag named `v<version>` publishes.

## One-time setup

Publishing uses [NuGet trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing):
GitHub Actions proves its identity with an OIDC token and nuget.org hands back a short-lived API key.
There is no long-lived API key in this repository, and nothing to rotate.

1. On nuget.org, sign in and choose **Account → Trusted Publishing → Add policy**:

   | Field | Value |
   |---|---|
   | Repository Owner | `poulfoged` |
   | Repository | `nest-factory` |
   | Workflow File | `ci.yml` (file name only) |
   | Environment | `nuget` |
   | Scopes | Push new packages and package versions |
   | Glob | `*`, or narrow to `elastic-factory` |

   The policy is scoped to the account that owns the packages, so create it while signed in as the
   account that should own `elastic-factory`. Public repositories activate the policy immediately;
   private ones stay provisional until the first successful publish.

2. Store the nuget.org profile name as a repository variable (it is not secret):

   ```bash
   gh variable set NUGET_USER --body "<your nuget.org profile name>"
   ```

   Use the profile name, not the e-mail address. The `NuGet/login` step reads it as `vars.NUGET_USER`.

3. `elastic-factory` is currently unclaimed on nuget.org (verified 2026-12: the package does not
   exist). The first successful publish claims the ID for the policy owner. If the ID must be owned
   by the same account as `nest-factory`, publish from that account or add the other account as a
   co-owner afterwards (**Manage package → Owners → Add**).

Renaming `.github/workflows/ci.yml`, or moving publishing into another workflow file, breaks
publishing until the policy is updated. The publish job is additionally gated on
`refs/tags/v*`, because policies cannot restrict which branch or tag triggered the run.

## Versioning

- The major version follows the Elastic client major, the way `nest-factory` 6.x followed NEST 6:
  `elastic-factory` 8.x targets `Elastic.Clients.Elasticsearch` 8.x, a future client 9 gets 9.0.0.
- Our own fixes and features are `8.0.x` / `8.1.x`. The dependency stays open (`8.18.3` and later
  8.x), so a client patch release does not require a package release.
- The library targets `net10.0` only; .NET 8 and 9 are out of support.
- `nest-factory` stays at 6.0.3. Do not publish 7.x/8.x under that ID: consumers on NEST 6 would be
  upgraded into a package that no longer compiles.
- The version in `source/ElasticFactory/ElasticFactory.csproj` is the default. A `v*` tag overrides it.

## Release a version

1. Update `<Version>` in `source/ElasticFactory/ElasticFactory.csproj` (optional when tagging).
2. Land the change on `master` and let CI go green.
3. Tag and push:

   ```bash
   git tag v8.0.0-alpha.1
   git push origin v8.0.0-alpha.1
   ```

CI then:

- restores and builds the whole solution in `Release`,
- runs both test projects,
- packs `elastic-factory` with `PackageVersion` taken from the tag,
- uploads `artifacts/elastic-factory.<version>.nupkg` and `.snupkg` as a workflow artifact,
- exchanges its OIDC token for a one-hour API key through `NuGet/login`, then pushes both files to
  nuget.org with `--skip-duplicate`.

If the login step fails, the trusted publishing policy does not match the repository, workflow file
or environment. If the push fails because the version exists, publish a new version; NuGet versions
are immutable.

## Manual release

Trusted publishing only works inside CI. For a manual release, either upload through the nuget.org
web portal (**Upload** → select the `.nupkg` → submit), or use a personal API key with the
*Push new packages and package versions* scope:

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

The web portal does not publish the symbol package; upload the `.snupkg` separately if you need it.
The account performing a manual publish becomes the package owner.

## Verify the package

```bash
unzip -l artifacts/elastic-factory.*.nupkg
```

Expected contents: `lib/net10.0/ElasticFactory.dll`, `lib/net10.0/ElasticFactory.xml`,
`README.md`, `logo.png`, and the nuspec describing the `Elastic.Clients.Elasticsearch` dependency.

Consume a prerelease from a scratch project:

```bash
dotnet add package elastic-factory --prerelease
```

## First release for lnx

`lnx` is the first consumer. Publish `8.0.0-alpha.1`, let lnx pin it, verify index initialization
against Elasticsearch 8.18.2 (an integration test lives in the lnx repository), then publish `8.0.0`
and switch lnx off the prerelease.

In the meantime lnx can consume a locally packed build:

```bash
dotnet pack source/ElasticFactory/ElasticFactory.csproj -c Release -o ~/nuget-local
dotnet nuget add source ~/nuget-local --name local-elastic-factory
```
