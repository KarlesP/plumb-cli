# plumb — feature implementation plan

**Role of this file.** `PLAN.md` records what was already ported from `the prior toolset` and why. This file
is forward-looking: the features still to build, in order, with an exit condition each.
the workspace `context.md` (not in this repo) holds the decisions (D1–D15) and the cross-language command contract — it wins on any
conflict. Do not restate contract details here; reference them.

**Provenance.** `the prior toolset` was built at a previous employer; this is delivered to a different client
(D13–D15). Generic Azure DevOps plumbing carries over, client-specific naming and defaults do
not, and `the prior toolset/` is reference to read rather than a directory to copy from. F0 exists because
the ported half of this codebase has not been through that yet.

**This is the reference implementation (D2).** Go and Rust replicate from what lands here, not from
this document. A behaviour decided while building net becomes the contract; if it belongs to all
three, record it in `context.md` §4 rather than only here.

## Where the code stands

Built and tested: global options, `variable search`, `variable replace`, `vg clone`, the
`AzureDevOps.Api` Refit port, `OutputWriter` (table/json/csv), the headless replace confirmation, a
top-level error handler, one Terminal.Gui screen. 48 tests across `OptionsTests`, `RenderingTests`,
`TuiScreenTests`, `ConfirmHeadlessTests`. `dotnet build` is clean and `dotnet test` is green.

Two defects found and fixed while build-testing on 2026-08-30, both worth knowing about because they
shaped the code the later features build on:

- **Headless `variable replace` opened the TUI.** The confirmation branch read
  `settings.Tui || !settings.Yes ? TuiApp.ConfirmReplace(...)`, so every replace without `--yes`
  started Terminal.Gui — on a machine with no intention of showing a UI. Replaced with
  `ConfirmHeadless`, which prints the plan and requires an explicit `y`. Only `--tui` reaches
  Terminal.Gui now, which is what §7 of the original plan always said.
- **No top-level exception handler.** A 401 printed a raw .NET stack trace. `Program.cs` now catches
  `ApiException` and `HttpRequestException` and prints one line. Note the trap: System.CommandLine
  has its own default handler that swallows the exception first, so
  `InvocationConfiguration.EnableDefaultExceptionHandler` must be set to `false` or the catch blocks
  never run.

Not built: everything below.

Two facts about the current code that the features below have to change:

- `AppServices.Build` hard-wires `UseDefaultCredentials = true` on the `HttpClientHandler`. That is
  Windows-only and blocks testing against anything but a domain-joined server.
- `IAzureDevOpsApi` carries api-versions as literals in the Refit attributes —
  `6.1-preview.2` on create, `5.1-preview.1` on update, nothing at all on the GETs, plus a
  commented-out `6.0-preview.2` variant. Refit attributes are compile-time constants, so negotiated
  versions cannot live there. F2 has to move version selection out of the attribute.

---

## F0 — De-brand and genericise — **DONE 2026-08-30**

**Why first.** `the prior toolset` was written for a previous employer; this is delivered to a different client. Their name and their server internals cannot ship in what is delivered elsewhere. Doing this
before F1–F8 means every later feature is written into clean namespaces instead of being renamed
afterwards, and a rename across a codebase with in-flight features is the kind of diff nobody reviews
properly.

What is actually there today — only `src/Cli/` was written fresh, the ported half was not touched:

| Location | Carries |
|---|---|
| `src/AzureDevOps.Api/**`, `src/CliServices/**` | `the prior namespaces` namespaces, 12 files, plus `<RootNamespace>` in `AzureDevOps.Api.csproj` |
| `src/AzureDevOps.Api/Models/DataTransferObjects.Git.cs:7` | `record a branded DTO` and its explicit conversion operator |
| `src/CliServices/a branded log-message class.cs` | branded filename and type name |
| `src/Cli/GlobalOptions.cs:19,27,96,97` | `https://devops` and `IT` — the prior organisation's server and collection, hardcoded twice each |

Tasks:

1. `the prior namespaces` → `Plumb.*` across namespaces, usings and `<RootNamespace>`. Mechanical, but do it
   as its own commit so the real changes later are readable.
2. `a branded DTO` → `ReleaseTagDetails`. Check callers first — it has an explicit
   operator from `GitRef`, so it is reachable from more than the declaration site.
3. `a branded log-message class` → `ServicesLogMessages`, file renamed with it.
4. **Defaults (D14).** `--devops` and `--collection` lose their built-in values. Order: flag → env
   (`$PLUMB_DEVOPS`, `$PLUMB_COLLECTION`) → config file → error naming all three. Note the
   current values are duplicated between `DefaultValueFactory` and the `?? "IT"` fallback at line 96
   — removing one and leaving the other reintroduces the default silently, so remove both.
5. Sweep for anything else organisation-specific: `grep the former organisation's name` over `src`
   and `tests` must come back empty.

**Exit:** the grep is empty, `dotnet build` and the 20 existing tests still pass, and `plumb variable
search` with no `--devops` fails with a message naming the flag, the env var and the config file
rather than silently querying a server that is not ours.

**Test:** one test asserting the resolution order and one asserting the error when nothing supplies a
server. The existing `OptionsTests` is the place for both.

**Not in this feature:** modernising the code. Rename and genericise only. Behaviour changes belong
to the feature that needs them, or they hide inside a 12-file rename.

---

## F1 — Auth — **DONE 2026-08-30**

**Why first.** Nothing else can be exercised against a real server until there is an auth path that
works off-domain. It is also the smallest of the features.

Shipped as `AzureDevOps.Api/Authentication/`: `IAuthenticator` with three implementations and
`AuthenticatorFactory` resolving the mode. Two details that are load-bearing and easy to undo by
accident:

- **`AuthenticatingHandler` is the innermost handler, below `HttpLoggingHandler`.** Requests flow
  outward-in, so the logger sees the request before the token is attached and a PAT can never reach
  the log file at any verbosity. Swapping the two handlers leaks credentials to disk.
- **An explicit mode never falls through.** `--auth pat` with no token is an error, not a quiet
  downgrade to integrated. A caller who asked for a token and silently got their Windows identity is
  authenticated as the wrong principal and finds out from someone else's audit log.

Verified end to end against the local server: `--auth ntlm` returns real variable-group rows with
secrets masked; `--auth pat` with the least-privilege token reaches `projects` and 401s on
`variablegroups`, which is D19's scope case showing up exactly as predicted.

Three modes, not two. Verified against the local test server on 2026-08-30: an unauthenticated
request returns 401, and `UseDefaultCredentials` from the host is rejected, because the host
(`GUNGNIR\cain`, WORKGROUP) and the server VM share no identity domain. Integrated auth only works
domain-joined — which the client's environment is and the test VM is not. So explicit NTLM
credentials are a first-class mode, not a workaround:

```
--auth pat|integrated|ntlm|auto    default auto
--pat <TOKEN>                      implies --auth pat
--user <DOMAIN\USER>               implies --auth ntlm
--password <PASSWORD>              or $PLUMB_PASSWORD, or prompt when a tty is available
```

| Mode | Sends | Works when |
|---|---|---|
| `pat` | `Authorization: Basic base64(":" + pat)` | cloud, and on-prem with PATs enabled |
| `integrated` | current Windows identity | caller is domain-joined to the server's domain |
| `ntlm` | explicit username and password | anywhere, workgroup included — **the only mode the test VM accepts** |

Resolution order for `auto`, first available wins: `--pat`, `$PLUMB_PAT`, `--user`/`--password`,
integrated. On non-Windows, integrated is not an option — `auto` with nothing else supplied is an
error naming every way to supply credentials, not a silent failure at the first 401.

**Never accept a password as a plain flag only.** `--password` on a command line lands in shell
history and process listings, so the env var and the prompt are required alternatives.

URL shapes differ between the two targets and both must work (D4):

```
on-prem   --devops http://test-server      --collection DefaultCollection   # port 80, no /tfs
cloud     --devops https://dev.azure.com/<org> --collection <org>
```

Tasks:

1. Add the two options to `GlobalOptions`, both `Recursive`, and carry them on `GlobalSettings`.
2. In `AppServices.Build`, select the handler from the resolved mode. PAT is
   `Authorization: Basic base64(":" + pat)` on the outgoing request; Windows integrated stays the
   existing `UseDefaultCredentials` handler.
3. Never log the token. `HttpLoggingHandler` already exists — check it redacts the `Authorization`
   header before adding a code path that sets one.

**Exit:** `plumb variable search <q> --pat <token>` returns rows from a cloud org, and the same binary
still works with `--auth windows` against an on-prem server. `HttpLoggingHandler` output contains no
token at any verbosity.

**Test:** unit tests on the resolution order across all three modes, on the `auto` fallback chain,
and on the error when nothing is supplied on a platform without integrated auth. One asserting
neither token nor password reaches the log at any verbosity. One asserting both URL shapes above
produce the correct request path.

---

## F2 — Endpoint manifest — **DONE 2026-08-30**

**Why before the probe.** The manifest is the single source of truth that both the real calls and
the probe read. Adding an endpoint to it must automatically add it to the probe — no second list.

Refit's attribute model cannot express a runtime-chosen api-version, so this feature is where the
client stops being purely attribute-driven:

- Keep `IAzureDevOpsApi` for the request/response shapes and serialization.
- Introduce a manifest record — id, area, method, path template, kind (`Read`/`Write`), candidate
  version list — and route version selection through a `DelegatingHandler` that rewrites or appends
  the `api-version` query parameter from the negotiated value.

**Key on `(route, method)`, not on resource name (D17).** Measured against the live server on
2026-08-30: `variablegroups` exposes two routes with different version floors —
`{project}/_apis/{area}/{resource}/{groupId}` from 3.1, and `_apis/{area}/{resource}/{groupId}` from
5.2. `the prior toolset` uses the org-scoped route to create and the project-scoped route to update, so one
negotiated version per resource would pick a version the chosen route rejects.

The handler approach means the Refit literals stop mattering rather than needing removal, which
keeps the diff small. Delete them once the handler is proven.

**Exit:** every endpoint the tool calls appears exactly once in the manifest, and a call issued with
an explicit `--api-version` carries that version on the wire regardless of the Refit attribute.

**Test:** `EndpointManifestTests` — method-keyed lookup, longest-route preference, append/replace of
the query parameter, other parameters preserved, override precedence.

**`--show-api-version`** prints one line per distinct endpoint to stderr (not per request: a paged
search issues one request per page and repeating the line is noise):

```
api-version  projects.list                7.1              GET (Read)
api-version  variablegroups.list          7.1              GET (Read)
api-version  variablegroups.update        5.1-preview.1    PUT (Write)
```

An endpoint the manifest does not describe is reported as `(not in manifest) pass-through` and left
untouched rather than guessed at. That report found two latent bugs on its first run — see below.

### What building this turned up

- **`variable replace` had never worked.** The replace overload of `VariableSearchAsyncService`
  builds a fresh `VariableSearchParameters` and omitted `Organization`, so it was null and Refit
  rendered `/{organization}/_apis/projects` as `/projects` — a 404 on every run. `Organization` is
  now `required`, which turns the omission into a compile error rather than a runtime 404.
- **The update route omitted the collection segment.** Every other route is
  `/{organization}/{project}/_apis/...`; the PUT was `/{project}/_apis/...`, so updates went to
  `/Test/_apis/...` and 404'd on-premises.
- **D21: negotiate to the highest version our DTOs satisfy.** With both fixed, the PUT reached the
  server and returned 400 at 7.1: `"Project information name is not valid for variable group"`.
  7.1 requires `variableGroupProjectReferences`; `VariableGroupUpdate` does not carry it. The
  identical body returns 200 at `5.1-preview.1`. So that one endpoint is pinned in the manifest, with
  a comment saying what to change to unpin it — which is exactly the per-(route, method) versioning
  D17 asked for, earning its keep on the first real write.

---

## F3 — Probe tier 1, `plumb doctor`, version cache and negotiation — **DONE 2026-08-31**

The payoff feature. Semantics are the same in all three implementations — classification table,
write safety, output — and live in `context.md`; only mechanics are here.

Tier 1 is discovery: `OPTIONS /_apis/{area}` returns each resource's `minVersion` / `maxVersion` /
`releasedVersion`. Roughly one request per area, read-only, no real queries. This is the default.

**Confirmed working, not theoretical.** Run by hand against the test server on 2026-08-30: four
areas, 244 resources, responses saved to `../fixtures/onprem/`. Parse those offline — the tier-1
parser needs no server to test.

The measured gap is the whole business case. This server released **7.1** and accepts up to **7.2**;
`the prior toolset` pins `5.1-preview.1` on update, `6.1-preview.2` on create, and nothing on the GETs.
Negotiation moves four versions in one step, which is where response shapes change and where F4's
`SchemaDrift` earns its keep.

Cache: `%APPDATA%\plumb\versions\<server-host>.json` on Windows, `~/.config/plumb/...` elsewhere.
Every command then picks the highest `Ok` version per endpoint from the cache instead of a literal.
`--api-version` overrides. Any `Unsupported` response refreshes the cache.

Tasks:

1. `plumb doctor` command, `--format` honoured (table default, json for machines).
2. Matrix renderer: endpoints down, versions across, one glyph per cell, legend, per-endpoint
   recommended column. Extends `OutputWriter` — do not add a table dependency.
3. Cache read/write, and wire negotiation into the F2 handler.

**A sixth classification, found on the live server 2026-08-30.** `OPTIONS /_apis/tokens` advertises
the `Pats` resource with `releasedVersion 0.0`, and every call to it returns 403
(`InvalidAccessException: The requested operation is not allowed`) — including as a collection
administrator. It is a cloud-only feature present in the on-prem route table but wired to refuse.

So `releasedVersion 0.0` means *advertised but not released*, and tier 1 must treat it as its own
state rather than folding it into `Ok`. Reporting the highest advertised version for such a resource
would negotiate straight into a guaranteed 403. Add `NotReleased` to the classification, and prefer
`releasedVersion` over `maxVersion` when picking a version — `maxVersion` on this resource is 7.2 and
completely unusable.

**Exit:** `plumb doctor` prints the matrix against a live server; a subsequent `variable search` sends
the negotiated version with no `--api-version` flag; deleting the cache file re-probes.

**Test:** classifier unit tests against recorded `OPTIONS` payloads. A cache round-trip test. One
test proving a stale cache entry is refreshed after an `Unsupported` response.

---

## F4 — Probe tier 2 (`--deep`) and write probing — **DONE 2026-08-31**

Tier 2 issues each read call at each candidate version and classifies the response. It catches what
tier 1 cannot: a version the server advertises but whose body no longer deserializes into our DTO —
`SchemaDrift`, the one that actually bites.

Writes stay unprobed unless both `--include-writes` and `--scratch-project <NAME>` are given (D9).
Under both, the probe creates a throwaway group, updates it, deletes it. Missing either flag, write
endpoints report `Skipped` — not an error, not a silent probe.

**Exit:** pointing `--deep` at a deliberately mismatched DTO produces `SchemaDrift`, not `Ok` and not
`Failed`. Without both write flags, no PUT or POST leaves the process.

**Test:** the `SchemaDrift` case with a DTO whose required property the fixture omits. A test
asserting zero write requests are issued when only one of the two flags is present.

---

## F5 — Provider abstraction (thin) — **DONE 2026-08-31**

D12: a provider emits files. It makes no API calls, needs no auth, and is testable offline.

```csharp
interface IRepoProvider
{
    string Name { get; }                                  // azdo | github | gitlab
    IEnumerable<GeneratedFile> Emit(ScaffoldRequest request);
}
```

`GeneratedFile` is a relative path plus content. Returning files rather than writing them is what
makes `--dry-run` free and the tests trivial — the provider is a pure function.

Three implementations differing only in which CI dialect and branch-policy format they write:
Azure Pipelines yml + branch policy JSON, GitHub Actions yml + ruleset JSON, GitLab CI yml +
protected-branch config. `GitVersion.yml` is strategy-driven and identical across providers, so it
is generated outside the provider, not three times inside it.

**Exit:** all three providers emit for the same `ScaffoldRequest`, and nothing in the provider layer
opens a socket.

**Test:** one snapshot test per provider. Snapshots are checked in and reviewed on change — that is
the point of them.

---

## F6 — `plumb repo init` — **DONE 2026-08-31**

Surface is D11, in `context.md` §4.1. Do not redesign it here.

Strategy drives the GitVersion config, per `../BRANCHING-VERSIONING-RELEASES.md` §5:

| `--strategy` | GitVersion | Branches |
|---|---|---|
| `trunk` | trunk-based workflow config | `main` + short-lived |
| `gitflow` | GitFlow workflow config | `main`, `develop`, `release/*`, `hotfix/*` |
| `monorepo` | one config per `--components` entry, each with its own `tag-prefix` | as `trunk` unless combined |
| `--gitversion <file>` | the supplied file, copied verbatim | untouched |

Two things this must get right, both called out in the branching doc:

- **Pin the GitVersion major version** in every emitted pipeline. The v5→v6 rename inverted the
  meaning of `ContinuousDelivery`; an unpinned task silently changes the versions it produces.
- **`paths:` trigger filters** in monorepo mode, one per component, or every component rebuilds on
  every commit.

`--dry-run` prints the file list and content to stdout and writes nothing. Without it, refuse to
overwrite an existing file unless `--yes` (D8's rule generalises: no silent destructive write).

**Exit:** `plumb repo init --strategy trunk --provider github --dry-run` prints a valid workflow and
GitVersion config; the non-dry run writes them; a second run without `--yes` refuses rather than
overwriting. Run it against this workspace and use what it emits (Track B, `context.md` §2.2).

**Test:** the overwrite refusal, and one test asserting `--dry-run` writes zero files.

---

## F7 — TUI completion — **DONE 2026-08-31**

Present: `SearchScreen`, plus `TuiApp.ConfirmReplace`. `Program.cs` currently makes bare `bd` print
help, with a comment saying the TUI is entered through a command that has already fetched something.

**The TUI is already opt-in and does not need stripping.** As of 2026-08-30 both call sites are
gated on `settings.Tui`, so a headless run never loads Terminal.Gui. Deleting the two files to
"focus on headless" would buy nothing and cost the F7 work already done.

Bare `bd` becoming the TUI (contract, `context.md` §4.1) is therefore a real change, not a flag flip:
the TUI needs a start state that has fetched nothing. Screens to add: variable-group detail, replace
plan with multi-select and diff, doctor matrix, log pane bound to the Serilog file sink.

The mode-selection rule is not optional and is easy to get wrong: stdout not a terminal means
headless **and** `--format` defaults to `json`, whatever `--tui` says. A piped `bd` must never hang.

**Exit:** every headless command reachable from the TUI; `bd | cat` produces JSON and exits.

**Test:** `TuiScreenTests` already drives Terminal.Gui without a terminal — extend it. One test for
the redirected-stdout rule.

---

## F8 — Packaging and CI — **DONE 2026-08-31**

`dotnet pack` as a global tool, matching `the prior toolset`'s `ToolCommandName` convention. Pipeline
generated by F6 pointed at this repo — the tool builds itself with its own output, which is the
honest test of Track B.

**Exit:** `dotnet tool install -g` produces a working `bd`.

---

## Order

F0 → F1 → F2 → F3 → F5 → F6 → F4 → F7 → F8.

F0 first and alone: a rename across 12 files must not share a commit with behaviour changes.
F1 and F2 are load-bearing: auth and the manifest sit under everything else. F5 and F6 jump ahead of
F4 because the scaffold half needs no server at all — it can be finished while server access is still
unresolved (`context.md` §8 Q3, Q4). F4 needs a live server to be worth anything.

Nothing here starts in Go or Rust until the net equivalent works (D3).
