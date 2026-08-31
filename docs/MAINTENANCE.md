# Maintenance

The recurring jobs, and the order their steps have to happen in. Diagrams are the contract.

> Expected to change as `doctor`, the version cache and `repo init` land. Update in the same commit
> as the behaviour.

## Adding an endpoint

The manifest is the single source of truth for which api-version a call is issued at, and adding an
entry to it is what makes the endpoint visible to the probe as well. There is deliberately no second
list to keep in step.

```mermaid
flowchart TD
    A["new endpoint needed"] --> B["OPTIONS /_apis/{area}<br/>against a real server"]
    B --> C["read minVersion, maxVersion,<br/><b>releasedVersion</b>"]
    C --> D{"releasedVersion<br/>is 0.0?"}
    D -->|yes| DX["advertised but not released.<br/>Do not use it — it will 403."]
    D -->|no| E["add an EndpointSpec:<br/>id, area, method, path regex,<br/>kind, candidate versions"]
    E --> F["declare it on IAzureDevOpsApi<br/><i>without</i> an api-version in the route"]
    F --> G["add a wrapper method"]
    G --> H{"does our DTO satisfy<br/>the newest version?"}
    H -->|no| I["order the version list with a<br/>working version first, and comment<br/>what unpins it"]
    H -->|yes| J["newest first"]
    I --> K["test: method-keyed lookup,<br/>route preference, version on the wire"]
    J --> K
    K --> L["save the OPTIONS response<br/>to fixtures/onprem/"]

    style DX fill:#8b2c2c,color:#fff
```

**Key on `(route, method)`, never on resource name.** Measured on a live server: `variablegroups` is
exposed on two routes with different floors — the project-scoped route from `3.1`, the
organisation-scoped one from `5.2`. One version per resource picks a version the chosen route
rejects.

**The newest version is not automatically the right one.** `variablegroups.update` is pinned at
`5.1-preview.1` because `7.1` requires a field `VariableGroupUpdate` does not carry, and the same
body succeeds at the older version. A version the server accepts is useless if our own model cannot
satisfy it.

## Releasing

```mermaid
flowchart LR
    F["feature/*"] -->|PR| M["main<br/><i>0.4.0-alpha.N</i>"]
    M -->|promote| D["develop<br/><i>0.4.0-rc.N</i>"]
    D -->|promote| P["release/prod<br/><i>0.4.0</i>"]
    P -->|release.yml| T(["tag v0.4.0"])
    T -->|release.yml| B["backmerge into main"]
    B -.->|"version floor now visible"| M

    style P fill:#1f5c2e,color:#fff
```

The backmerge closes the loop and is **load-bearing, not tidy**. In a promote-forward model the tag
lands on the most downstream branch, so `main` and `develop` never have it in history and version
from a stale floor. Measured: with `v0.3.0` on `release/prod` and no backmerge, `main` computes
`0.1.0-alpha`; after the backmerge, `0.4.0-alpha.1`. Nothing fails when it is skipped — every
upstream version is simply wrong, which is why `release.yml` does it rather than a document asking
someone to remember.

Branch roles and the full rules are in [`BRANCHING.md`](BRANCHING.md).

## Bumping the SDK

```mermaid
flowchart TD
    A["new .NET patch or LTS"] --> B["edit global.json<br/><i>on its own, in its own commit</i>"]
    B --> C["dotnet restore --locked-mode"]
    C --> D{"restore clean?"}
    D -->|no| E["regenerate the lock files<br/>and review the diff"]
    D -->|yes| F["build, test, smoke"]
    E --> F
    F --> G{"reproducible job<br/>still identical?"}
    G -->|no| H["a different SDK is a<br/>different compiler.<br/>Expected — record the new hashes."]
    G -->|yes| I["merge"]
    H --> I
```

`rollForward` is `disable` on purpose: the exact SDK is required, not merely sufficient. Keeping the
bump in its own commit is what makes it reviewable and revertable — a version change buried in a
feature diff is invisible.

## Dependencies

Package versions are exact in the project files and transitive versions are pinned by
`packages.lock.json`. CI restores with `--locked-mode`, so a dependency moving underneath us is a red
build rather than a silent difference between two machines.

To take an update deliberately: change the version, `dotnet restore` to regenerate the lock files,
commit both together. Committing a project change without its lock file will fail CI, which is the
intended behaviour.

## What runs when

```mermaid
flowchart LR
    subgraph triggers
        A["push to feature/* or hotfix/*"]
        B["PR into main, develop, release/prod"]
        C["push to a protected branch"]
        D["push to release/prod"]
    end

    A --> UT["<b>unit tests</b><br/>restore + test, ~30s"]
    B --> UT
    B --> BP["<b>branch policy</b><br/>merge direction"]
    B --> V
    C --> V["<b>verify</b><br/>build, test, smoke,<br/>pack, clean tree,<br/>reproducibility"]
    D --> R["<b>release</b><br/>tag + backmerge"]
```

`unit tests` and `verify` overlap on promotion pull requests, deliberately. A promotion is where a
change reaches an environment someone depends on, and a thirty-second check that reports *only* on
the tests is worth having beside a longer one whose red could be the build, the smoke tests, the pack
or the reproducibility check. Fast green plus slow red says immediately that the tests are not the
problem.
