# plumb — what was rebuilt and why

Recreation of `the prior toolset` with Spectre.Console replaced. This documents the decisions taken during
the port, what is verified, and what is not.

## 1. Why Spectre had to go

Spectre.Console is good at what it does, and what it does is **rich one-shot output**: tables,
status spinners, `MultiSelectionPrompt`, markup. What it does not provide is an application model —
no widget tree, no focus management, no event loop, no resize handling, no way to build a screen the
user stays inside and navigates.

the prior toolset's search command shows the seam. It opens `AnsiConsole.Live(table)`, appends rows as they
arrive, and then exits. The user cannot scroll it, filter it, or select from it, because there is
nothing running to receive a keystroke. That is not a Spectre defect; it is a category difference.

Terminal.Gui v2 is the .NET library in the same category as ratatui and bubbletea, and the only
mature one: a retained-mode widget toolkit with `Application.Run`, a driver abstraction, focus and
key routing, and a `FakeDriver` that makes screens testable without a terminal.

## 2. Replacement map

| Concern | the prior toolset | plumb |
|---|---|---|
| Argument parsing | `Spectre.Console.Cli` (`AsyncCommand<TSettings>`, settings inheritance) | `System.CommandLine` 2.0.11 — options marked `Recursive` replace `AlphaCliSettings` inheritance |
| Interactive UI | `AnsiConsole.Live`, `MultiSelectionPrompt` | Terminal.Gui v2 — `SearchScreen`, marked `ListView` |
| Headless tables | Spectre `Table` | `Rendering/OutputWriter` — padded columns, plus JSON and CSV. No dependency |
| DI glue | `ConsoleInfrastructure` (`TypeRegistrar`/`TypeResolver`) | `Microsoft.Extensions.DependencyInjection` directly; Spectre's registrar shim is gone |
| Log level switch | `LogInterceptor` + `LoggingLevelSwitch` | Level is known at parse time, so the switch is unnecessary |
| REST client | Refit | unchanged |
| Business logic | `CliServices` | unchanged, copied verbatim |

`System.CommandLine` was already a `PackageReference` in `Cli.csproj` at `2.0.0-beta2` and never
used — the code was Spectre-only. It is now a live dependency at the stable `2.0.11`.

## 3. Bugs fixed in passing

**The DI settings scan.** the prior toolset resolved the API base URL by iterating a hard-coded array of
settings types until one had a non-empty `AzUri`, throwing `InvalidOperationException("Null
AlphaCliSettings")` at runtime if a new settings class was added and not registered there. Parsing
now completes before the container is built, so the URL is an ordinary constructor argument and the
failure mode does not exist.

**Clone's positional indexes.** `VariableGroupCloneSettings` declared `CommandArgument` indexes
0, 1, 2, 3 and then **5** — index 4 was skipped. Replaced by named `--from ORG/PROJ` and
`--to ORG/PROJ` pairs, which also removes the "which of these five positionals is which" problem.

**Contradictory default.** `AlphaCliSettings.AzUri` carried `[DefaultValue("https://devops")]` while
its initializer said `"https://azdevopsapp"`. One default now, in one place.

**Replace could run unattended by accident.** The confirmation prompt was the only thing standing
between a query and a bulk write. A replace with no terminal to confirm at and no `--yes` is now
refused before any request is issued.

## 4. Deliberate behaviour changes

- `--unattended` is kept as an alias of `--yes`, so existing scripts keep working.
- `--exact` and `--project` are real flags on `variable search`. the prior toolset hard-coded them.
- Piped output defaults to JSON. A table full of padding is not what a pipe wants.
- Secrets are masked in every renderer *and* excluded from the TUI filter, so typing a known secret
  value cannot reveal which row holds it.

## 5. Versions, and one constraint worth knowing

| Package | Version | Note |
|---|---|---|
| Terminal.Gui | **2.0.0** | See below |
| System.CommandLine | 2.0.11 | Stable |
| Refit | 8.0.0 | Was transitive via `Serilog.Exceptions.Refit`; now direct |
| Serilog | 4.2.0 | File sink only |

**Terminal.Gui is pinned to 2.0.0 because it is the last release targeting net8.0.** Every version
from 2.0.1 onward — up to the current 2.4.17 — targets **net10.0** exclusively. This machine has
only the .NET 8 SDK, so 2.0.0 is what builds here.

Moving to 2.4.x means installing the .NET 10 SDK and retargeting all four projects. Worth doing when
the toolchain allows; nothing in this codebase depends on a 2.0.0-only API.

## 6. Testing

37 tests, all passing. Notably the TUI is covered rather than assumed: `SearchScreen` separates
construction from `Application.Run`, so tests build the real view tree on Terminal.Gui's
`FakeDriver`, assign `Filter.Text`, and assert the table reacted — the actual `TextChanged` wiring,
with no terminal and nothing blocking.

Covered: CSV escaping (RFC 4180), secret masking across all three renderers, table alignment and
absence of trailing whitespace, verbosity letter mapping, piped-format fallback, `--from`/`--to`
parsing, filter matching, and the marked-list-to-selection mapping the replace service consumes.

Not covered: anything that requires the server. `Application` is process-global static state, so the
Terminal.Gui tests are marked `DisableParallelization`.

Compare with the original: `the prior toolset/tests/CliTests` has every `[Fact]` commented out, and its
fixture mocks `AzureDevOpsApiWrapper` — the project's own abstraction — so even once enabled it
could not have caught a wire-format problem.

## 7. Not verified

**No run against a live Azure DevOps Server.** Everything below the CLI boundary — Refit
serialization, continuation-token paging, integrated auth, the variable-group create and update
payloads — is carried over unchanged from a shipping tool, but "unchanged and compiling" is not
"exercised". First real run should be a `variable search` against a known variable group.

Specifically unproven here:

1. Refit 8.0.0 behaves like the version `the prior toolset` resolved transitively. The interface compiles
   unchanged, but serializer and `ApiResponse` behaviour was not exercised against a server.
2. Integrated auth (`UseDefaultCredentials = true`) still works on net8.0 against the on-prem host.
3. The variable-group update path. `VariableReplaceService` is copied verbatim, including its
   hard-coded `api-version=5.1-preview.1` — which is exactly the guesswork the `plumb doctor` probe in
   the Go and Rust plans is designed to end. Porting that probe here is the obvious next step.

## 8. Next

1. Run `plumb variable search` against the real server; fix whatever Refit 8 surfaces.
2. Port the api-version probe (`plumb doctor`) from the sibling plans — it applies here identically.
3. Retarget to net10.0 and take Terminal.Gui 2.4.x when the SDK is available.
4. Decide whether this or one of the Go/Rust siblings is the one that ships, and delete the others.
