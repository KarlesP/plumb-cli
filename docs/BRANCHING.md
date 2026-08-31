# Branching

A modified GitFlow. Work flows in one direction only:

```
feature/*  ->  main  ->  develop  ->  release/prod
```

## Read this first: the names are not the conventional ones

In textbook GitFlow, `develop` is where work integrates and `main` is what production runs. **Here it
is the other way round.** `main` is the integration branch, and `release/prod` is production.

Anyone arriving with GitFlow habits will assume `main` is production and be wrong, so the rule is
worth stating plainly: **a commit on `main` is not released. A commit on `release/prod` is.**

| Branch | Role | Deployed to | Stable? |
|---|---|---|---|
| `feature/*` | One change in progress | nothing | no |
| `hotfix/*` | One urgent production fix | nothing | no |
| `main` | Integration. Everything lands here first | nothing, or a scratch environment | builds and tests pass |
| `develop` | Staging. What is being validated for the next release | staging | yes |
| `release/prod` | Production. The current released state | production | yes, and tagged |

## The flow

```mermaid
gitGraph
    commit id: "initial"
    branch develop
    checkout develop
    branch release/prod
    checkout main
    branch feature/probe
    checkout feature/probe
    commit id: "probe tier 1"
    commit id: "doctor command"
    checkout main
    merge feature/probe
    checkout main
    branch feature/cache
    checkout feature/cache
    commit id: "version cache"
    checkout main
    merge feature/cache
    checkout develop
    merge main tag: "staged"
    checkout release/prod
    merge develop tag: "v0.4.0"
```

As a promotion pipeline:

```mermaid
flowchart LR
    F["feature/*<br/><i>one change</i>"] -->|"PR, review, CI green"| M["main<br/><i>integration</i>"]
    M -->|"promote when a batch is ready"| D["develop<br/><i>staging</i>"]
    D -->|"promote when validated"| P["release/prod<br/><i>production</i>"]
    P -.->|"tag"| T(["v0.4.0"])
    H["hotfix/*"] -->|"urgent only"| P
    P -.->|"backmerge, required"| M
    P -.->|"backmerge, required"| D
```

## Rules

**One direction.** Changes enter at `feature/*` and move right. Nothing is committed directly to
`develop` or `release/prod` — they only ever receive merges from the branch to their left.

**`main` is not production.** It is the first place a change lands after review. It should build and
pass tests at all times, but it is not what anyone runs.

**Promotion is a deliberate act, not a schedule.** `main` to `develop` happens when a batch of work
is worth validating together. `develop` to `release/prod` happens when that batch has actually been
validated. Neither is automatic — an automatic promotion is just a slower way of committing straight
to production.

**Every merge into `release/prod` is tagged.** The tag is the release. An untagged production merge
leaves nothing to roll back to and nothing for `GitVersion` to count from.

**Hotfixes are the one exception to the direction rule.** See below.

**Feature branches are short.** They merge to `main`, not to each other. A feature branch that
outlives two promotions is not a feature branch, it is a fork.

## Hotfixes and backmerges

A production defect that cannot wait for the pipeline branches from `release/prod`, not from `main`.
Branching from `main` would drag every unreleased change on `main` into production along with the
fix, which is how a one-line fix becomes an outage.

```mermaid
flowchart LR
    P["release/prod"] -->|"branch from production"| H["hotfix/ntlm-401"]
    H -->|"1. fix, PR, merge"| P2["release/prod<br/><i>tagged v0.4.1</i>"]
    P2 -->|"2. backmerge"| M["main"]
    P2 -->|"3. backmerge"| D["develop"]
```

Three steps, and **the third is the one that gets skipped**:

1. Branch `hotfix/<what-broke>` from `release/prod`. Fix only that. A hotfix that also tidies
   something up is not a hotfix.
2. Merge into `release/prod` and tag. Production is now correct.
3. **Backmerge `release/prod` into both `main` and `develop`.**

Step 3 is not optional and it is not tidying up. `main` and `develop` do not contain the fix, so the
next `develop -> release/prod` promotion carries the old code forward and **reverts the hotfix**. The
symptom is a defect that reappears at the next release with no commit that obviously caused it, and
it costs an afternoon to work out why.

Backmerge into both, not just `main`. Going only to `main` leaves `develop` broken until the next
`main -> develop` promotion, and anything validated on staging in the meantime is validated against
code that is missing the fix.

Do it immediately after the production merge, in the same sitting. A backmerge that waits for
tomorrow is a backmerge that waits for the incident review.

## Enforcement, and its limits

Server-side branch protection requires GitHub Pro on a private repository, so the promotion
direction is **not blocked** on this repo. Two things stand in for it, and neither is a lock:

| Mechanism | What it does | What it cannot do |
|---|---|---|
| `.github/workflows/branch-policy.yml` | Fails a pull request whose head/base pair is not part of the flow, and warns on hotfix PRs about the backmerge | Cannot block the merge — that needs a *required* status check, which needs protection |
| `.githooks/pre-push` | Refuses a direct push to `main`, `develop` or `release/prod` | Only on a machine where the hook is installed, and `--no-verify` bypasses it |

Enable the hook once per clone:

```bash
git config core.hooksPath .githooks
```

To get real enforcement, either upgrade to GitHub Pro or make the repository public. Until then the
direction rule is a convention that two alarms are attached to.

## Naming

```
feature/f3-probe-tier-1
feature/repo-init-scaffold
hotfix/ntlm-401-on-workgroup
```

Lower case, hyphenated, prefixed. The prefix is load-bearing rather than decorative: the
branch-policy workflow matches on it, so a branch named `fix-something` is recognised as neither a
feature nor a hotfix and its pull request fails the direction check.

## Why not trunk-based

`docs/BRANCHING-VERSIONING-RELEASES.md` §8 recommends trunk-based for a pre-1.0 component with one
maintainer, on the grounds that GitFlow's machinery protects against a problem that does not exist
yet. That recommendation stands on its own terms and is deliberately not being followed here: this
tool is delivered to a client, and having a branch that unambiguously represents "what the client is
running" is worth the extra ceremony even before 1.0.

Revisit if the promotion steps start being done in batches of one, which is trunk-based with more
steps.

## Versioning

`GitVersion.yml` derives every version from branch and history. **GitVersion 5.12.0**, pinned:

```bash
dotnet tool install --global GitVersion.Tool --version 5.12.0
dotnet-gitversion /showvariable SemVer
```

Because the branch names do not carry their conventional roles, every branch is configured
explicitly and no preset is used. Stock `GitFlow/v1` would put clean release numbers on the
integration branch and prerelease numbers on production — and nothing would fail; the versions would
just be wrong.

| Branch | GitFlow role it plays | Config key | Label | Increment | Example |
|---|---|---|---|---|---|
| `release/prod` | production (`main`) | `release` | none | Patch | `0.4.0` |
| `develop` | release branch | `develop` | `rc` | None | `0.4.0-rc.3` |
| `main` | integration (`develop`) | `main` | `alpha` | Minor | `0.4.0-alpha.7` |
| `feature/*` | feature | `feature` | branch name | Inherit | `0.4.0-f3-probe.2` |
| `hotfix/*` | hotfix | `hotfix` | `hotfix` | Patch | `0.4.1-hotfix.1` |

Two entries look wrong at a glance and are not:

- **`main` carries `-alpha`.** It is the integration branch. Clean versions belong to `release/prod`.
- **`develop` increments `None`.** The version arrives from `main` already bumped; this branch only
  adds an `rc` counter. Incrementing here would bump twice for one change.

Production is configured under the `release` key rather than a key of its own, because that key's
built-in regex `^releases?[/-]` also matches `release/prod`. Narrowing it removes the competing
match instead of racing it.

### The backmerge is what keeps versions correct

`.github/workflows/release.yml` tags each promotion into `release/prod`, then **backmerges
`release/prod` into `main`**.

That second step is not housekeeping. In a promote-forward model the release tag lands on the most
*downstream* branch, so `main` and `develop` never have it in their history and GitVersion computes
their versions from a stale floor. Measured on this repository: with `v0.3.0` on `release/prod` and
no backmerge, `main` reported `0.1.0-alpha`; after the backmerge it reported `0.4.0-alpha.1`.
`develop` picks the floor up at the next `main -> develop` promotion.

Nothing fails when the backmerge is skipped. Every upstream version is simply wrong, which is why it
is automated rather than documented as a step to remember.

### Driving the increment

Branch defaults cover the ordinary case. Beyond that, a commit or merge message trailer:

```
+semver: major | minor | patch | none
```

Worth using for breaking changes specifically: a renamed or removed flag is invisible to any
branch-name heuristic, so someone has to say so out loud.

Tags are the absolute floor. `git tag v2.0.0` on `release/prod` overrides everything above.
