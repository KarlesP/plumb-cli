# Test environments — cloud and local Azure DevOps

How to get servers to point `bd` at. Two real targets (cloud and on-prem), one fake (mocked HTTP),
and the rule for which one proves what.

Verified against Microsoft docs on 2026-08-29. Two facts changed recently enough to catch people out
and are called out in place: **new cloud organisations now require an Azure subscription**, and
**Azure DevOps Server 2022 and later dropped Windows 10 as a client OS**.

---

## 1. Three tiers, cheapest first

Do not start with the heaviest one. Most of the test suite must never touch a real server at all.

| Tier | Target | Cost to run | Proves |
|---|---|---|---|
| 0 | Mocked HTTP (wiremock and recorded fixtures) | none | paging loop, name matcher, probe classifier, renderers, scaffold output |
| 1 | Azure DevOps Server Express (local VM) | a VM, ~40 GB on an SSD, an evaluation licence | PAT auth, NTLM auth, real wire format, `OPTIONS` probe behaviour, api-version negotiation, schema drift |
| 2 | Azure DevOps Services (cloud) | free tier, needs an Azure subscription linked | **deferred** — the cloud URL shape and nothing else. See §2 |

Tier 0 is where nearly all tests live — `context.md` §5. Tier 1 exists to record fixtures for tier 0
and to prove the auth paths, which cannot be faked usefully.

**The local server was originally tier 2 and is now tier 1.** The reordering is deliberate: once it
was running it turned out to prove *everything* the cloud org was going to prove, plus things the
cloud org could not. PAT auth works against it (verified 2026-08-30), so the one capability that
justified going to cloud first is covered on-prem. Meanwhile the probe, version negotiation and
`SchemaDrift` are only real against a specific server generation, and the client runs on-prem.

**Cloud is deferred, not planned.** The only thing it still covers is the cloud URL shape —
`https://dev.azure.com/{org}` with no collection layer, against on-prem's
`http://host/DefaultCollection`. That is string building, and wiremock asserts it at tier 0 without
an account. A real cloud organisation proves the real service accepts what we build, and no customer
is on the real service.

Revisit only if one of these becomes true: the client moves to cloud, a second client is cloud, or the
"product later" of §2.2 targets cloud tenants. Note it; do not build for it.

**One genuine gap, and cloud is the wrong fix.** The test VM serves plain HTTP, so nothing exercises
TLS — certificate validation, redirect handling, and whether
`AllowUnencryptedAuthentication` is papering over a bug. The client's server is almost certainly
HTTPS. Bind a self-signed certificate in IIS on the VM: cheaper than a cloud organisation, and closer
to what the client actually runs.

---

## 2. Cloud organisation — deferred, kept for reference

### 2.1 The subscription requirement

As of the current docs: *"You need an active Azure subscription to create new organizations.
Existing organizations and free tier limits aren't affected."*

So the free tier still exists and is still free — but the sign-up flow asks you to pick an Azure
subscription for billing before it will create the organisation. If you do not have one, create a
free Azure account first. Nothing bills unless you exceed the free tier.

Free tier per organisation: first 5 users on Basic, unlimited private Git repos, Boards, one
Microsoft-hosted CI/CD job (30 hours/month), one self-hosted job, 2 GiB Artifacts.

### 2.2 Create it

1. Sign in at <https://dev.azure.com> with a Microsoft, GitHub, or work account.
2. **New organization**.
3. Name it (letters, digits, hyphens; must start and end alphanumeric; under 50 characters), pick a
   hosting geography, select the Azure subscription, **Continue**.
4. You land at `https://dev.azure.com/{org}`.

Organisations cannot be created through the API — only the web portal. Everything *inside* one
(projects, groups, variables) is fully scriptable, which is what §2.4 uses.

### 2.3 A PAT for `bd`

User settings (top right) → **Personal access tokens** → **New Token**.

| Setting | Value |
|---|---|
| Scopes | **Variable Groups: Read & manage**, **Project and Team: Read**. Add **Code: Read** only when the git endpoints get a CLI surface |
| Expiry | 30 days for a test token. Short is correct — it is going into a shell |
| Organisation | the one you just made |

Copy it once; it is not shown again. Then:

```powershell
$env:PLUMB_PAT = "<token>"
plumb variable search AiTags --devops https://dev.azure.com/<org> --collection <org>
```

**Do not put the token in a flag in a script or a pipeline** — it lands in shell history and process
listings. `$PLUMB_PAT` is in the resolution order for exactly this reason (net `FEATURES.md` F1).

Note the shape difference from on-prem: cloud has no collection layer, so `--collection` takes the
organisation name and the URL carries it too. This is the first place the host-agnostic work (D4)
gets exercised — if the URL building assumes on-prem shape, it breaks here.

### 2.4 Seed it with something worth searching

An empty organisation proves nothing. Create a project and a few variable groups whose names
exercise the matcher.

```bash
az extension add --name azure-devops
az devops configure --defaults organization=https://dev.azure.com/<org>
echo $PLUMB_PAT | az devops login --organization https://dev.azure.com/<org>

az devops project create --name Sandbox

# names shaped <Application>_<Environment>_<Server> — the convention plumb parses
for name in Payments_DEV_web01 Payments_PROD_web01 Reporting_DEV_web02 Reporting_UAT_web02; do
  az pipelines variable-group create \
    --project Sandbox --name "$name" \
    --variables AiTags=enabled Region=weu ConnectionString=placeholder
done
```

Then add at least one **secret** variable by hand in the portal (Pipelines → Library → a group →
the lock icon). Secrets are the thing D10 says must be masked in every renderer and excluded from
the TUI filter, and a group with no secret in it cannot catch a regression there.

Also create one group that does **not** fit the convention (`legacy-shared-config`). The matcher has
to handle it without throwing — a real server always has one.

### 2.5 Record fixtures while you are here

The first time this works, capture the raw responses into `tests/fixtures/`. That is what makes tier
0 meaningful: the probe classifier tested against real server output rather than invented JSON
(`context.md` §5). Capture per api-version — that is the whole point.

---

## 3. Tier 1 — local Azure DevOps Server (primary)

### 3.1 The blocker on this machine

Azure DevOps Server Express is free, supports every feature of the full product, and is limited only
to five users. It installs on a client OS for evaluation and personal use, and bundles SQL Server
Express. That part is all good.

The problem is the OS matrix:

| Azure DevOps Server version | Supported client OS |
|---|---|
| Azure DevOps Server (2025) and 2022 | **Windows 11 24H2 only** |
| Azure DevOps Server 2020 | Windows 10 Professional or Enterprise, 1809 or later |

This machine is **Windows 10 Education 19045 (22H2)**. So the current release will not install on the
host, and 2020 is the only version whose matrix mentions Windows 10 — and it names Professional and
Enterprise, not Education. Education is built from Enterprise and in practice installs, but it is
not on the list, so treat it as "probably works, unsupported" rather than a guarantee.

Host capacity is otherwise fine and the binding constraint is disk, not CPU:

| Resource | Have | Need for a VM |
|---|---|---|
| RAM | 32 GB | 4 GB min / 8 GB startup / 16 GB max, dynamic |
| Cores | 24 logical | 4, fine |
| Disk | see below | ~40 GB actual, **on an SSD** |

**Put the VM on an SSD, not on whichever drive has the most free space.** Learned the hard way:
`D:` has the most room and is the only spinning disk in the machine (`WDC WD10JPCX`, 5400rpm SATA).
The Azure DevOps Server install is SQL Express creating databases — small random writes, the worst
possible workload for that drive, and the install crawled. Microsoft's own guidance says SSD.

| Letter | Disk | Media | Use for a VM |
|---|---|---|---|
| C | 1 | SSD, 970 EVO Plus 500GB | only if space allows |
| D | 0 | **HDD**, WD10JPCX 5400rpm | **no** |
| E | 2 | SSD, 970 EVO 1TB | **yes** — where the VM lives |
| F | 3 | Kingston USB stick | never |

A dynamic VHD only consumes what is written, so the 80 GB cap is not 80 GB on disk — expect ~35–40
GB once the server and SQL Express are in. Watch free space on the host drive during the install.

Microsoft's own recommendation is 90 GB disk and an SSD, and to prefer a server OS unless the
install is for evaluation or personal use. This one is for evaluation.

### 3.2 Three ways to get there

| Option | What | Verdict |
|---|---|---|
| **A. Windows Server 2022 VM** | Hyper-V VM, Server 2022 evaluation (180 days, free, no key), install Azure DevOps Server Express | **Recommended.** Supported combination, legitimate evaluation licence, closest to a real on-prem target |
| **B. Windows 11 VM** | Hyper-V VM running Windows 11 24H2, Express on top | Works, needs a Windows 11 licence you already hold. No advantage over A |
| **C. Server 2020 Express on the host** | No VM. Install straight onto Windows 10 | Fast, no VM overhead, and an *older* server is arguably the better probe target — but unsupported on Education, and it puts SQL Express and IIS on your working machine permanently |

Take A. C's upside is real but it is not worth contaminating the host; if you want an old-generation
server to test the probe against, make that a *second* VM later rather than the first one.

### 3.3 Option A, concretely

**Hyper-V is already enabled on this machine** — WSL2 runs on it. Verified 2026-08-29:
`HypervisorPresent` is `True`, the `vmms` service is running, and the Hyper-V PowerShell module is
present. Nothing to install and no reboot needed.

Two notes rather than steps:

- **Run the VM cmdlets elevated**, or add your account to the local **Hyper-V Administrators** group.
  Unelevated, `Get-VM` fails with a permissions error that reads like Hyper-V is missing when it is
  not.
- **Cap WSL's memory first.** There is no `~/.wslconfig`, so WSL2 may take up to half of RAM (16 GB
  here) and hold it. Running an 8 GB VM alongside that leaves Windows short. Create
  `%USERPROFILE%\.wslconfig`:

  ```ini
  [wsl2]
  memory=8GB
  processors=8
  ```

  Then `wsl --shutdown` to apply. Adjust upward later if a build inside WSL starts thrashing.

Hyper-V's old reputation for breaking things came from **VirtualBox and VMware Workstation**, which
could not coexist with the hypervisor. Neither is installed here, and Docker Desktop uses the WSL2
backend — the same hypervisor, no conflict.

**Get the media.** Windows Server 2022 evaluation ISO from the Microsoft Evaluation Center; Azure
DevOps Server from <https://learn.microsoft.com/azure/devops/server/download/azuredevopsserver> —
pick the **Express** edition.

**Create the VM**, on D: because of the disk numbers above:

```powershell
New-VM -Name azdo-test -MemoryStartupBytes 8GB -Generation 2 `
       -NewVHDPath "D:\VMs\azdo-test.vhdx" -NewVHDSizeBytes 80GB
Set-VM -Name azdo-test -ProcessorCount 4
Add-VMDvdDrive -VMName azdo-test -Path "D:\iso\WindowsServer2022.iso"
```

**Install Windows Server 2022**, then run the Azure DevOps Server Express installer inside the VM and
take the defaults. Express bundles SQL Server Express, so there is no separate database install. The
wizard finishes at `http://<vm-name>:8080/tfs`.

**Networking.** Use an external virtual switch so the host can reach the VM by name. This matters
more than it looks: Windows integrated auth negotiates against a hostname, and a NAT'd VM reachable
only by IP will fall back to NTLM in ways that make auth failures hard to read.

**Collections.** On-prem has the collection layer cloud does not — the default is
`DefaultCollection`. So:

```powershell
plumb variable search AiTags --devops http://azdo-test:8080/tfs --collection DefaultCollection --auth windows
```

Compare that against the cloud invocation in §2.3. The two URL shapes differing is the on-prem/cloud
split the tool has to absorb.

**Seed it** the same way as §2.4 — the `az devops` CLI works against on-prem, with the URL pointing at
the collection.

### 3.4 SQL Server, and the Full-Text trap

Azure DevOps Server Express bundles SQL Express, so normally there is nothing to do. If the bundled
step fails — an interrupted install will do it — SQL has to go in by hand, and there are two
requirements that are easy to miss and expensive to discover late.

**Both are hard requirements:** Azure DevOps Server needs the **Database Engine** *and* **Full-Text
and Semantic Extractions for Search**, installed together. The collation must be
`SQL_Latin1_General_CP1_CI_AS` — accent sensitive, case insensitive, not binary.

**The trap: `/MEDIATYPE=Core` does not contain Full-Text.** For SQL Express, Full-Text ships only in
the *Advanced Services* media (`SQLEXPRADV`). Passing `/FEATURES=SQLEngine,FullText` against Core
media installs the engine, silently skips Full-Text, and **exits 0**. Nothing fails until the Azure
DevOps configuration wizard rejects the instance much later.

So: download with `/MEDIATYPE=Advanced`, and verify by service name rather than by exit code.

```powershell
Start-Process 'C:\install\SQL2022-SSEI-Expr.exe' -Wait -ArgumentList `
  '/ACTION=Download','/MEDIAPATH=C:\install\sqlmedia-adv','/MEDIATYPE=Advanced','/QUIET'
Start-Process 'C:\install\sqlmedia-adv\SQLEXPRADV_x64_ENU.exe' -Wait -ArgumentList '/Q','/X:C:\install\sqlexpradv'

Start-Process 'C:\install\sqlexpradv\setup.exe' -Wait -ArgumentList @(
  '/Q','/ACTION=Install','/IACCEPTSQLSERVERLICENSETERMS'
  '/FEATURES=SQLEngine,FullText'
  '/INSTANCENAME=MSSQLSERVER'
  '/SQLCOLLATION=SQL_Latin1_General_CP1_CI_AS'
  '/SQLSYSADMINACCOUNTS="BUILTIN\Administrators"'
  '/SQLSVCACCOUNT="NT AUTHORITY\NETWORK SERVICE"'
  '/SQLSVCSTARTUPTYPE=Automatic','/TCPENABLED=1')

Get-Service MSSQLSERVER, MSSQLFDLauncher | Select-Object Name, Status, StartType
```

`MSSQLFDLauncher` is the Full-Text Filter Daemon Launcher. Present and running means Full-Text is
really there; exit code 0 does not. If the engine is already installed, re-run setup from the
Advanced media with `/FEATURES=FullText` alone to add it in place.

**Pin the SQL version.** `go.microsoft.com/fwlink/?linkid=2216019` is evergreen and now resolves to
SQL Server 2025. The current Azure DevOps Server supports SQL 2025 and 2022, but Azure DevOps Server
2022.x supports only 2022 and 2019 — so an evergreen link can hand you a SQL the server refuses. Use
the versioned SQL Server 2022 Express download instead.

### 3.5 No container option

There is no Microsoft-published container image for Azure DevOps Server, and the supported-platform
docs list Windows Server and Windows client installs only. Community images exist; they are
unsupported, usually stale, and for a tool whose headline feature is *detecting what version a
server speaks*, testing against an unofficial build of unknown provenance is worse than not testing.

---

## 4. Which target proves which feature

Mapping to the feature plans, so neither environment gets built for nothing:

| Feature | Tier 0 | Tier 1 (cloud) | Tier 2 (local) |
|---|---|---|---|
| F0 de-brand, F5 provider, F6 `repo init` | all of it | — | — |
| F1 auth | resolution order, redaction | **PAT path** | **Windows integrated path** |
| F2 manifest | api-version reaches the wire | — | — |
| F3 probe tier 1, `doctor` | classifier, cache round-trip | matrix against a current server | **matrix against an older generation** |
| F4 probe tier 2, `SchemaDrift` | the classifier | — | **the real drift case** |
| F7 TUI | screens without a terminal | — | — |

Read the last column: tier 2 earns its cost on F1, F3 and F4 and nothing else. If those three slip,
the VM can wait.

---

## 5. A least-privilege account for API work

Least privilege comes from the **account**, not from PAT scopes. A PAT can never do more than its
owner can, so the account permissions are the real control and the scopes are a second, coarser
filter on top.

### 5.1 The identity

The server is a workgroup machine, so identities are local Windows accounts. In the VM, elevated:

```powershell
$pw = Read-Host -AsSecureString 'Password for bd-svc'
New-LocalUser -Name 'bd-svc' -Password $pw -FullName 'the client service' `
              -Description 'Least-privilege API account for the Test project' -PasswordNeverExpires
```

### 5.2 Permissions — Readers plus exactly one grant

| Where | Setting |
|---|---|
| Organization settings, Users | add `TEST-SERVER\bd-svc`. **Stakeholder** access if only boards and builds are needed, **Basic** if it also touches code |
| Project, Settings, Permissions, **Readers** | add `bd-svc` — read-only across work items, builds and code |
| Project, Settings, **Repositories**, Security, `bd-svc` | **Create repository** to **Allow** |

That combination grants read on boards and pipelines, plus repository creation, and nothing else. No
work-item writes, no queueing builds, no administration.

### 5.3 PAT scopes

Sign in **as `bd-svc`**, then User settings, Personal access tokens, New Token:

| Scope | Why |
|---|---|
| Code — Read, write & manage (`vso.code_manage`) | required to *create* a repository; no narrower scope exists |
| Work items — Read (`vso.work`) | board items |
| Build — Read (`vso.build`) | pipeline results |

`code_manage` is broader than it looks, and that is unavoidable — Azure DevOps has no create-only
code scope. It is safe here only because the account is a Reader, which is the whole reason §5.2
comes first.

**Verified 2026-08-30** with a token carrying exactly these three scopes:

| Call | Result |
|---|---|
| read projects, repositories, work items, build definitions | allowed |
| create repository | allowed |
| create work item | **401** |
| read variable groups | **401** |

Two things that surprised us and are worth carrying forward:

- **A missing scope returns 401, not 403.** Identical status to a bad token, so an error message that
  says "check your credentials" sends people down the wrong path. Distinguish the two.
- **These scopes cannot exercise `bd`'s own core feature.** Variable groups need
  `vso.variablegroups_read`. Issue a *separate* token for that rather than widening this one — the
  point of a least-privilege token is lost the moment it accumulates scopes.

There is no API path to creating a PAT on-prem: `_apis/tokens/Pats` exists in the route table with
`releasedVersion 0.0` and returns 403 to every caller, including a collection administrator. PAT
lifecycle management is an Azure DevOps Services feature. Create tokens in the web portal, signed in
**as the account whose privileges you want** — a token inherits its creator's identity, so one made
as an administrator is an administrator token whatever its scopes say.

### 5.4 The calls

`scripts/azdo-smoke.ps1` exercises all three against this server:

```powershell
$env:PLUMB_PAT = '<token>'
.\scripts\azdo-smoke.ps1 -Pat $env:PLUMB_PAT -NewRepoName bd-scratch
```

Every api-version in it is **7.1** — the `releasedVersion` this server reports for all five
resources, confirmed by `OPTIONS` and recorded in `fixtures/onprem/`. Do not copy api-versions from
Azure DevOps cloud documentation; this server is a different generation and the numbers differ.

Two shapes worth knowing before writing anything against these APIs:

- **Work items need two calls.** WIQL returns ids only; a batch `GET wit/workitems?ids=` hydrates
  them. No single call returns fields from a query.
- **`build` and `pipelines` are different areas.** Classic build definitions and their results live
  under `build`; the newer YAML `pipelines` area exposes `runs`. This server has both. `build` is the
  one with the history.

---

## 6. Safety

`--scratch-project` for anything that writes. Point it at `Sandbox`, never at a project holding
something you care about — write probing creates a variable group, updates it and deletes it (D9),
and a probe run against a real project is a bad afternoon.

Neither of these environments is the client's server. Nothing here is a substitute for confirming
their server generation and whether PATs are enabled on it (`context.md` §8, Q3).

---

## Sources

- [Setup & upgrade requirements — Azure DevOps Server](https://learn.microsoft.com/en-us/azure/devops/server/requirements?view=azure-devops-server)
- [Create an organization — Azure DevOps](https://learn.microsoft.com/en-us/azure/devops/organizations/accounts/create-organization?view=azure-devops)
- [Install and configure Azure DevOps Server](https://learn.microsoft.com/en-us/azure/devops/server/install/get-started?view=azure-devops-server)
- [Azure DevOps Server download](https://learn.microsoft.com/en-us/azure/devops/server/download/azuredevopsserver?view=azure-devops)
- [Azure DevOps Services pricing](https://azure.microsoft.com/en-us/pricing/details/devops/azure-devops-services/)
- [Manually install SQL Server for Azure DevOps Server](https://learn.microsoft.com/en-us/azure/devops/server/install/sql-server/install-sql-server?view=azure-devops-server)
- [SQL Server collation requirements](https://learn.microsoft.com/en-us/azure/devops/server/install/sql-server/collation-requirements?view=azure-devops-server)
- [SQL Server 2022 Express download](https://www.microsoft.com/en-us/download/details.aspx?id=104781)
