# Branching, versioning and releases

How to pick a branching strategy and a repository layout, how SemVer is derived from git history with
GitVersion, and how the three meet in Azure DevOps pipelines and production releases.

Written against what is in this folder today: `the prior toolset` (.NET 6, shipping), plus `the client-go` and
`the client-rs` (two implementations of its replacement, M0 scaffold). Section 8 is the concrete
recommendation for exactly that situation.

---

## 1. The two decisions are independent

They get discussed together and they are not the same axis:

- **Branching strategy** (GitFlow, trunk-based, release-branch) — *when code becomes releasable*.
- **Repository layout** (monorepo, multi-repo) — *what lives next to what*.

Every combination is workable. A monorepo on trunk-based is Google's model; a monorepo on GitFlow is
common in enterprises with scheduled releases; multi-repo on trunk-based is the typical microservice
shop. **Pick each on its own merits.** The only real coupling is versioning: a monorepo forces a
decision about whether the repo has one version or many (§6).

---

## 2. GitFlow

Long-lived `main` and `develop`, plus short-lived `feature/*`, `release/*`, `hotfix/*`.
Work lands on `develop`; a `release/x.y` branch stabilises it; the release merges to `main` and is
tagged; hotfixes branch from `main` and merge back to both.

```
main      ──●─────────────────●────────────●──   tags: v1.0.0, v1.0.1, v1.1.0
             \               /            /
release       \        ●───●             /       release/1.1
               \      /                 /
develop   ──●───●────●──────●──────────●────
             \       \       \
feature       ●───●   ●───●   ●───●
```

**Use GitFlow when at least two of these hold:**

| Condition | Why it forces GitFlow |
|---|---|
| You support more than one released version at once | `hotfix/*` and `support/*` branches are the mechanism |
| Releases are scheduled, not continuous | `release/*` gives a stabilisation window that trunk-based has to fake with flags |
| A release requires sign-off, UAT, or a change-advisory board | The release branch is the thing under review, and it can accept fixes while `develop` moves on |
| Consumers cannot upgrade on your schedule | Shipping a library or an installed tool, rather than a service you deploy |
| Regulated environment needing an auditable "what went to production" artefact | The release branch plus tag is that record |

**Costs, stated honestly:** every change merges twice or three times; long-lived branches drift and
merge conflicts scale with the drift; CI must build five branch classes; "which branch is this fix
on" becomes a recurring question. GitFlow is a real cost paid for a real benefit — parallel
supported versions. **If you do not need parallel supported versions, you are paying for nothing.**

### Trunk-based, the alternative

One long-lived branch (`main`). Short branches merge within a day or two behind pull requests.
Releases are tags on `main`; if stabilisation is needed at all, a `release/x.y` branch is cut *from*
a tag, on demand, and usually never again.

**Use trunk-based when:** one version is live at a time, releases are frequent or on-demand, and the
team is small enough that "everyone integrates daily" is achievable rather than aspirational.

### Decision, compressed

> Do you have to patch version N while N+1 is in development?
> **Yes → GitFlow** (or trunk-based plus on-demand support branches, if that is rare).
> **No → trunk-based.** Cut a release branch the day you first need one.

---

## 3. Monorepo vs multi-repo

**Monorepo:** several deployable or publishable units in one repository, with one history.

**Use a monorepo when:**

| Condition | Why |
|---|---|
| Components change together | One PR, one review, one atomic commit, no cross-repo version dance |
| Shared code between them | No internal package publish/consume loop just to move a helper |
| Same team owns all of it | Repo boundaries that do not follow team boundaries cause friction, not isolation |
| You want one source of truth for tooling | One `.editorconfig`, one lint config, one pipeline template |
| Coordinated release of several units | The tag means something across all of them |

**Use multi-repo when:**

| Condition | Why |
|---|---|
| Different teams, different cadences, different access | Repo permissions are the cheapest real boundary |
| Independent lifecycles | Component A ships weekly, component B twice a year |
| Open-sourcing one component | Extraction later is painful; separate now |
| Repository size or clone time is already a problem | Rarely the deciding factor below hundreds of thousands of files |

**The monorepo tax, paid up front:** pipelines must filter by path or every push builds everything;
versioning needs an explicit per-package or whole-repo decision (§6); tags need prefixes; a naive
`git describe` stops meaning anything useful.

`the prior toolset/azure-pipelines.yml` already pays part of this tax:

```yaml
trigger:
  paths:
    include:
      - azure-pipelines.yml
      - src/*
      - tests/*
```

That path filter is the core monorepo mechanism. Scale it to one pipeline per component, each
filtered to its own directory.

---

## 4. Semantic versioning — what the number means

`MAJOR.MINOR.PATCH`, incremented on breaking change / backwards-compatible feature / backwards-
compatible fix. Pre-release suffixes (`1.2.0-beta.3`) sort before the release.

The part teams get wrong: **SemVer is a promise to a consumer, so first decide who the consumer is.**

| Artefact | Consumer | What MAJOR means |
|---|---|---|
| NuGet library (`the prior API namespace`) | Other code, compiled against it | Source or binary breaking change |
| CLI tool (`the prior toolset`, `bd`) | Humans and scripts | Removed or renamed command, flag or output format |
| Deployed service | Its callers | Breaking API change |

For a CLI, **the command surface and the machine-readable output format are the public API.**
Renaming `--unattended` to `--yes` is a MAJOR change unless the old name keeps working — which is
exactly why the `the client` scaffolds keep `--unattended` as a hidden alias.

---

## 5. GitVersion

> **These examples are GitVersion 6 syntax and this repository is pinned to 5.12.0.**
> `workflow:`, `label:`, `deployment-mode:` and `is-main-branch:` do not exist in v5; the
> equivalents are no preset, `tag:`, `mode:` and `is-mainline:`. The live configuration is
> `GitVersion.yml` at the repository root, and `docs/BRANCHING.md` explains the branch mapping.
> Read this section for the reasoning, not for values to copy.


GitVersion derives the version from branch names, tags and merge history, so no one hand-edits a
version file and no two builds claim the same number.

### Version this repository against GitVersion 6

`the prior toolset/GitVersion.yml` is currently:

```yaml
mode: Mainline
branches: {}
ignore:
  sha: []
merge-message-formats: {}
```

Two problems.

**First, `mode: Mainline` was removed in GitVersion 6.** From the project's own breaking-changes
document: *"The `Mainline` mode and the related implementation has been removed completely. The new
`Mainline` version strategy should be used instead."* The same release renamed the deployment modes,
and the rename inverts meanings, which is the dangerous part:

| GitVersion 5 | GitVersion 6 |
|---|---|
| `mode: ContinuousDelivery` | `deployment-mode: ManualDeployment` |
| `mode: ContinuousDeployment` | `deployment-mode: ContinuousDelivery` |
| `mode: Mainline` | removed — use `strategies: [Mainline]` |
| `tag:` | `label:` |
| `is-mainline:` | `is-main-branch:` |

A config that says `ContinuousDelivery` means something different on either side of that upgrade.
Pin the GitVersion major version in the pipeline and migrate deliberately.

**Second, `Mainline` contradicts the branches the pipeline builds.** The pipeline triggers on
`master`, `develop`, `feature/*`, `bugfix/*`, `release/*` — GitFlow — while the config asks for
mainline (trunk-based) versioning. Pick one; today the repository is telling GitVersion one story
and its branch names another.

### Config for GitFlow

```yaml
# GitVersion.yml — GitFlow
workflow: GitFlow/v1
```

That preset is enough for most repositories: `main` gets clean versions, `develop` gets `-alpha`,
`release/*` gets `-beta`, `feature/*` gets `-<branch-name>`, `hotfix/*` inherits. Override only what
you must:

```yaml
workflow: GitFlow/v1
branches:
  main:
    regex: "^master$|^main$"      # this repo's default branch is master
  bugfix:                          # the pipeline builds bugfix/*; GitFlow/v1 does not define it
    regex: "^bugfix?[/-](?<BranchName>.+)"
    source-branches: [develop, main, release, support, hotfix]
    increment: Inherit
    label: "{BranchName}"
```

### Config for trunk-based

```yaml
# GitVersion.yml — trunk-based
workflow: TrunkBased/v1
```

Or, staying explicit rather than leaning on a preset:

```yaml
strategies:
  - ConfiguredNextVersion
  - MergeMessage
  - TaggedCommit
  - Mainline
branches:
  main:
    regex: "^master$|^main$"
    deployment-mode: ContinuousDelivery
    is-main-branch: true
```

### Driving the increment

Three mechanisms, in ascending order of explicitness:

1. **Branch defaults** — `feature/*` bumps minor, `hotfix/*` bumps patch. Zero effort, coarse.
2. **Commit message trailers** — `+semver: major|minor|patch|none` in a commit or merge message.
   Configured by the `*-version-bump-message` regexes shown in GitVersion's defaults.
3. **Tags** — `git tag v2.0.0` sets the floor absolutely. Use this for the MAJOR bumps that matter.

For a CLI tool, mechanism 2 is worth adopting as a convention: a breaking flag change is invisible
to any branch-name heuristic, and someone has to say so out loud.

### When GitVersion is the wrong tool

**Nerdbank.GitVersioning** — a committed `version.json` per directory, so each package in a monorepo
carries its own version without tag-prefix contortions. Better fit for independent per-package
versioning (§6); .NET-centric, and versions become a reviewed file change rather than derived state.

**Plain `git describe` plus tags** — for a single-artefact repository this is genuinely enough, and
it is zero configuration and zero dependency. Do not install a versioning tool to avoid typing
`git tag`.

**Release-please / semantic-release** — derive the version and the changelog from Conventional
Commits, and open the release PR for you. Strong choice if the team already writes
`feat:` / `fix:` commits; overkill otherwise.

---

## 6. Versioning inside a monorepo

The decision a monorepo forces. Two viable answers, one to avoid.

### Option A — one version for the whole repository

Every component ships as `2.4.0` whether or not it changed. Tags are plain `v2.4.0`.
GitVersion works out of the box, nothing special is needed.

Good when components are released together and are versions *of the same product*.
Bad when consumers see churn: `the client-go 2.4.0` released with no changes because the Rust one moved
teaches people to ignore version numbers.

### Option B — independent versions per component

Each component has its own tag namespace, and GitVersion runs per component with a matching prefix:

```
tags:  the prior toolset/v3.1.0   the client-go/v0.2.0   the client-rs/v0.1.4
```

```yaml
# the client-go/GitVersion.yml
workflow: TrunkBased/v1
tag-prefix: "the client-go/v"
```

Run it scoped to the component directory, and pair it with the pipeline path filter so a component
only builds and versions when it actually changed. Note the ordering trap: `ignore.paths` filters
commits out of GitVersion's calculation, but **the path filter on the pipeline trigger is what stops
the build from running at all** — you want both, and they must agree.

Good when components have genuinely independent lifecycles. Costs a versioning config per component
and a tag-prefix convention everyone must follow.

### What not to do

Do not version by date or build counter (`2026.08.20.3`) *and also* call it SemVer. It carries no
compatibility information, which is the only thing SemVer is for. A build number is fine as a build
number; keep it in `Build.BuildNumber` and out of the package version.

---

## 7. Azure DevOps wiring

### Version once, at the top of the build

The existing pipeline already does the right thing:

```yaml
- task: PowerShell@2
  displayName: Set SemVer from git history
  inputs:
    targetType: inline
    script: dotnet gitversion /output buildserver /showvariable SemVer /updateassemblyinfo AssemblyInfo.cs /ensureassemblyinfo
```

`/output buildserver` publishes GitVersion's variables into the pipeline and sets the build number,
so downstream tasks consume one authoritative value:

```yaml
- task: DotNetCoreCLI@2
  inputs:
    command: pack
    versioningScheme: byEnvVar
    versionEnvVar: Build.BuildNumber
```

Two requirements that break this silently when missed, both already satisfied here:

```yaml
- checkout: self
  fetchDepth: 0          # GitVersion needs full history; a shallow clone yields wrong versions
  persistCredentials: true
```

Prefer the `gitversion/setup` + `gitversion/execute` marketplace tasks over the `dotnet gitversion`
tool invocation when you want the major version pinned explicitly and visible in the YAML.

### Trigger filters

Per component, so a monorepo does not rebuild everything on every push:

```yaml
trigger:
  branches:
    include: [master, develop, release/*, hotfix/*]
  paths:
    include: [the client-go/*, .azure/the client-go.yml]
```

Note that `paths` filters do not apply to tag triggers, and that a PR trigger is configured
separately (or by branch policy, which is the better place for it).

### Stages, and where production approval lives

```yaml
stages:
- stage: Build          # compile, test, version, publish artefacts. No deployment.
- stage: DeployTest     # auto, on develop
- stage: DeployProd     # gated, on master or on a tag
  condition: and(succeeded(), startsWith(variables['Build.SourceBranch'], 'refs/tags/v'))
  jobs:
  - deployment: prod
    environment: Production      # approvals and checks attach HERE, not in the YAML
```

**Approvals belong on the Environment object, not in pipeline YAML.** YAML is editable by whoever
can push; an Environment's approvers and checks are governed separately, which is the whole point of
the gate. This is also the answer to "how do we stop someone shipping to production by editing a
file".

`the prior toolset` currently deploys through a *classic* release pipeline (definition id 3, per the badge in
its README). Classic releases still run but are on the way out and cannot be reviewed as code.
Migrating that stage into the YAML pipeline with an `environment:` and approvals is worth doing on
its own merits, independently of anything else in this document.

### Build once, promote the same artefact

Never rebuild between environments. The artefact tested in `DeployTest` is the artefact that reaches
production; rebuilding discards the evidence the tests produced. The build stage publishes; deploy
stages consume.

### Tag the commit that shipped

At the end of a successful production deployment, push the tag GitVersion derived, so the released
version is discoverable from git alone rather than only from pipeline history. This is also what
makes the next version calculation correct.

---

## 8. Recommendation for this repository

Three components (`the prior toolset`, `the client-go`, `the client-rs`), effectively one maintainer, one of them
in production and two pre-1.0 — where `the client-go` and `the client-rs` are explicitly two candidate
implementations of one replacement, not two products.

**Layout: monorepo.** It already is one, and the reasons hold — shared plan documents, shared command
surface contract between the two `the client` implementations, one owner, and a decision pending about
which implementation survives. Splitting now would mean maintaining a contract across three repos in
order to eventually delete two of them.

**Branching: trunk-based for the `the client` components. GitFlow only if `the prior toolset` needs it.**

For pre-1.0 components with no released users, GitFlow's machinery protects against a problem that
does not exist yet. `main` plus short-lived branches plus tags is enough. Revisit at 1.0.

`the prior toolset` is the one that might genuinely need GitFlow — apply the §2 test: **is there ever a
production hotfix to ship while a different version is in development?** If yes, keep GitFlow and fix
the config contradiction in §5. If in practice `master` is always what production runs, its
GitFlow-shaped branch list is ceremony and it should move to trunk-based too.

**Versioning: independent per component (Option B), with tag prefixes.**
`the client-rs` and `the client-go` will move at completely different rates, and `the prior toolset` should not
inherit a version bump because a scaffold changed.

**Concrete steps, in order:**

1. Answer the GitFlow question for `the prior toolset` (hotfix-while-developing: yes or no).
2. Fix `the prior toolset/GitVersion.yml` — replace `mode: Mainline` with the workflow matching the answer to
   step 1. Pin the GitVersion major version in the pipeline task at the same time.
3. Add `GitVersion.yml` with `tag-prefix` to `the client-go/` and `the client-rs/` when they first ship
   something. Not before — an unreleased scaffold does not need a version.
4. Give each component its own pipeline YAML with a `paths:` trigger filter.
5. Migrate `the prior toolset`'s classic release pipeline to a YAML `DeployProd` stage with an `environment:`
   carrying the approval.
6. Adopt `+semver:` commit trailers for breaking CLI changes, since no branch heuristic can see a
   renamed flag.

Steps 1 and 2 are worth doing regardless of everything else: today the repository's versioning config
and its branch names disagree, and on a GitVersion 6 upgrade that config stops working outright.

---

## 9. Verify before adopting

GitVersion 6 configuration keys were taken from the project's current documentation and breaking-
changes notes. Confirm against the exact GitVersion version pinned in the pipeline before committing
config — the v5-to-v6 rename inverted the meaning of `ContinuousDelivery`, and a config that parses
cleanly can still produce versions that are silently wrong.
