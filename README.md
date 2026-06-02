# plumb

[![BSD-3-Clause](https://img.shields.io/badge/licence-BSD--3--Clause-blue.svg)](LICENSE)

A single-binary CLI for Azure DevOps Server and Azure DevOps Services: inspect and edit variable
groups, and discover what api-versions a given server actually supports.

The name is the job. *Plumb the depths* — the version probe measures how deep a server's API support
goes. A *plumb line* checks that something is true — the doctor matrix checks that an advertised
version is actually usable. And plumbing is what this is: infrastructure nobody sees until it leaks.

## Why it exists

Azure DevOps api-versions are a moving target, and on-premises servers move at a different rate from
the cloud. Tools that hard-code a version work until the server is upgraded, then fail in ways that
look like anything but a version problem. `plumb` reads the versions a server advertises and picks
one, per endpoint, per route.

## Build

Requires the SDK pinned in `global.json` — **.NET 10.0.400**, LTS, supported to November 2028.
`rollForward` is disabled, so that exact SDK is required rather than merely sufficient: a different
SDK is a different compiler, and determinism starts there.

```bash
dotnet restore --locked-mode      # fails if the lock files do not match
dotnet build   --configuration Release --no-restore
dotnet test    --configuration Release --no-build
```

### Tests

```bash
dotnet test                                          # unit tests, no network

dotnet publish src/Cli/Cli.csproj -c Release -o published
tests/smoke/run.sh published/plumb                   # smoke tests
```

The smoke tests run the published binary against a mock HTTP server
(`tests/smoke/mock_server.py`) and check the things only a real process shows: exit codes, which
stream output went to, whether a failure prints a message or a stack trace, and whether secrets stay
masked in every renderer. The mock speaks HTTP rather than standing in for our own client, so a
change that breaks the wire format fails here — mocking the client wrapper would pass regardless,
which is the mistake the original test suite made.

CI runs two workflows. `unit tests` runs on every push and finishes in about a minute. `verify` runs
on the protected branches, tags and their pull requests, and adds the Release build, the smoke tests,
packaging, a clean-working-tree check and a reproducibility check.

The version is not stored in a file. GitVersion 5.12.0 derives it from branch and history, CI passes
it to `build` and `pack`, and a local build with no version gets `0.0.0-local` so it cannot be
mistaken for a release. See `docs/BRANCHING.md`.

`packages.lock.json` is committed for every project. `--locked-mode` turns a moved transitive
dependency into a failed restore instead of a silent difference between two machines.

## Install

**From a release** — self-contained, no .NET runtime needed. Download the archive for your platform
from the [releases page](../../releases), unpack it, put `plumb` on your PATH.

The binaries are around 105 MB. They are not trimmed on purpose: Terminal.Gui and Refit both resolve
types by reflection, and a trimmed build of either fails at runtime rather than at build time — a
smaller download is not worth a tool that crashes on the third screen.

**As a .NET global tool** — much smaller, needs the .NET 10 runtime:

```bash
dotnet tool install --global --add-source <path-to-nupkg> plumb
```

**From source:**

```bash
dotnet pack src/Cli/Cli.csproj -c Release -o packages
dotnet tool install --global --add-source ./packages plumb
```

## Use

Every command needs a server and a collection. There is deliberately no built-in default — a default
server address is one organisation's internal detail, and a wrong one turns a typo into a silent
query against somebody else's server.

```bash
export PLUMB_DEVOPS=https://devops.example.com
export PLUMB_COLLECTION=DefaultCollection
export PLUMB_PAT=...            # or PLUMB_USER / PLUMB_PASSWORD

plumb variable search AiTags
plumb variable search AiTags --values --format json
plumb variable replace AiTags -n disabled          # prints a plan, asks before writing
plumb vg clone --from Org/ProjA --to Org/ProjB MyGroup

plumb doctor                    # what api-versions does this server support?
plumb doctor --format json
plumb doctor --clear-cache
```

### `plumb repo init`

Writes the branching, versioning and pipeline configuration for a repository. Host-agnostic, and the
only command that contacts nothing — no `--devops`, no credentials.

```bash
plumb repo init --strategy gitflow --provider github --dry-run
plumb repo init --strategy trunk   --provider azdo
plumb repo init --strategy monorepo --provider gitlab                 --components services/api:api-v,apps/web
plumb repo init --strategy gitflow --provider github --gitversion ./our-GitVersion.yml
```

| | |
|---|---|
| `--strategy` | `trunk`, `gitflow`, `monorepo` |
| `--provider` | `azdo`, `github`, `gitlab` |
| `--dry-run` | prints every file **and its content**, writes nothing |
| `--yes` | permission to replace files that already differ |

Re-running is safe: a file whose content already matches is reported `unchanged`, not overwritten, so
adding a component does not demand permission to rewrite everything else. A file that *differs* is
never replaced without `--yes` — the command reports every file it would clobber and exits 1.

`--gitversion` takes a file and uses it verbatim. Someone with a working versioning configuration
should not have to re-express it in our vocabulary to use the rest of this.

### `plumb doctor`

Asks each area what it supports via `OPTIONS /_apis/{area}` — one request per area, read-only, no
real query issued — then records the answer so every later command uses it.

```
ENDPOINT               STATUS  USING          SERVER MIN  SERVER RELEASED
variablegroups.list    ok      7.1            3.1         7.1
variablegroups.update  ok      5.1-preview.1  3.1         7.1
projects.list          ok      7.1            1.0         7.1
```

Note the second row: the server released 7.1 and `plumb` still sends `5.1-preview.1`, because 7.1
requires a field the update request does not carry. The highest version a server supports is not
always the highest one you can use.

#### Going deeper

```bash
plumb doctor --deep --project Test
plumb doctor --include-writes --scratch-project Sandbox
```

`--deep` issues the real read calls instead of asking what is supported, which is the only way to see
a version the server advertises **and accepts** whose body no longer fits our model. That is
`SchemaDrift`, it exits **2**, and tier 1 cannot detect it by construction.

Reads that need an identifier the probe cannot invent are reported `skipped`, not guessed at: a 404
from a made-up id is indistinguishable from an endpoint that is absent.

Write endpoints are never probed by default, and need **two** flags rather than one. Probing a write
means performing one — a throwaway variable group is created, updated and deleted — so the second
flag forces the caller to name the project where that happens. Scratch groups are named
`plumb-probe-<timestamp>` so a leak from an interrupted run is obvious.

Cached per server at `%APPDATA%\plumbersions\<host>.json`. Version selection is
`--api-version`, then the cache, then the manifest, so a first run works with no probe.

### Authentication

Three modes, because integrated auth only works when the caller and the server share an identity
domain — true inside a corporate network, false for a workgroup server or any non-Windows caller.

| `--auth` | Sends | Works when |
|---|---|---|
| `pat` | `Authorization: Basic base64(":" + token)` | cloud, and on-premises with PATs enabled |
| `integrated` | the current Windows identity | caller is domain-joined to the server's domain |
| `ntlm` | an explicit user name and password | anywhere, workgroup included |
| `auto` (default) | first of the above that has credentials | |

An explicit mode with missing credentials is an error, never a silent fall-through — a caller who
asked for a token and quietly got their Windows identity is authenticated as the wrong principal.

### Seeing which api-version was used

```bash
plumb variable search AiTags --show-api-version
```

```
api-version  projects.list                7.1              GET (Read)
api-version  variablegroups.list          7.1              GET (Read)
api-version  variablegroups.update        5.1-preview.1    PUT (Write)
```

One line per endpoint, on stderr, so it does not contaminate piped output. `--api-version <VER>`
forces one version for every call.

Note the third line. That endpoint is pinned below the server's released version on purpose: at 7.1
the update call requires a field the request model does not carry, and the identical body succeeds at
`5.1-preview.1`. The highest version a server supports is not always the highest one *you* can use,
which is why versions are chosen per route and per method rather than per resource.

## The TUI

```bash
plumb                                   # home screen
plumb doctor --tui                      # the probe matrix, with a detail pane
plumb variable search AiTags --tui      # browse and filter results
plumb variable replace AiTags -n x --tui  # multi-select which groups change
```

| Screen | |
|---|---|
| home | where the tool is pointed, and what can be done from here |
| search | live filter over an already-fetched result set |
| group detail | every variable in a group, not only the ones that matched |
| replace | multi-select over the affected groups |
| doctor | endpoint matrix with the detail of the selected row |
| log | tail of the log file, `r` reloads |

**A redirected stdout overrides `--tui`.** A TUI where nothing can read it hangs forever, so piping
always stays headless — the same rule, and the same reason, as the JSON default.

## Output

`table` by default, `json` or `csv` on request. Piping switches to JSON automatically — a table full
of padding is not what a pipe wants. Secret variable values are masked in every renderer.

## Layout

```
src/AzureDevOps.Api/     REST client, authentication, endpoint manifest and version handling
src/CliServices/         search and replace logic, independent of the CLI
src/Cli/                 command tree, output rendering, TUI
tests/CliTests/          77 tests, no network
fixtures/onprem/         recorded OPTIONS responses from a real server
docs/                    feature plan, test environments, branching and versioning
```

## Contributing

Branching is a modified GitFlow that promotes forward: `feature/* -> main -> develop -> release/prod`.
Note that `main` is the **integration** branch here and `release/prod` is production — the opposite
of the conventional roles. See `docs/BRANCHING.md` before opening a branch.

## Documentation

| | |
|---|---|
| [`docs/USAGE.md`](docs/USAGE.md) | how an invocation flows: resolution, auth, versioning, output |
| [`docs/SUPPORT.md`](docs/SUPPORT.md) | triage — symptom to cause to fix |
| [`docs/MAINTENANCE.md`](docs/MAINTENANCE.md) | adding endpoints, releasing, bumping the SDK, what CI runs when |
| [`docs/BRANCHING.md`](docs/BRANCHING.md) | branch model and versioning |
| [`docs/FEATURES.md`](docs/FEATURES.md) | the feature plan, F0 onward |
| [`docs/TUI-LIBRARIES.md`](docs/TUI-LIBRARIES.md) | why Terminal.Gui, and the alternatives |

## Status

Working: variable search, variable replace, variable-group clone, three auth modes, per-endpoint
api-version selection.

Next: the version probe itself (`plumb doctor`), a negotiation cache, and repository scaffolding.
See `docs/FEATURES.md`.

## Licence

BSD 3-Clause. See [LICENSE](LICENSE).

## Provenance

Rewritten from an in-house .NET 6 toolset built for a previous employer. Only the generic Azure
DevOps plumbing carried over — REST calls, paging, serialization, the command shape. Anything
specific to that organisation was removed rather than renamed: branded namespaces, a default server
address, a default collection.

There is deliberately no built-in server default. A default address turns a typo into a silent query
against somebody else's server, which is a worse failure than being asked for a flag.

Published from a snapshot rather than a clone: stripping identifying references from the working
tree would have left them in the commit messages.
