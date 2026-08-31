# Recorded fixtures — on-prem Azure DevOps Server

Captured 2026-08-30 from the local test VM (`TEST-SERVER`, Azure DevOps Server Express,
`DefaultCollection`, port 80). Real server output, not hand-written JSON — which is the entire point
per `../../context.md` §5.

| File | What | Resources |
|---|---|---|
| `options-distributedtask.json` | `OPTIONS /_apis/distributedtask` — variable groups live here | 92 |
| `options-core.json` | `OPTIONS /_apis/core` — projects | 13 |
| `options-git.json` | `OPTIONS /_apis/git` — repos, refs, tags | 86 |
| `options-wit.json` | `OPTIONS /_apis/wit` — work items | 53 |

These are the **probe tier 1** responses. Each resource entry carries `minVersion`, `maxVersion` and
`releasedVersion`, which is what the classifier reads. Use them to unit-test the tier-1 parser
without a server.

## What this server supports

| Area | Resource | min | max | released | Route |
|---|---|---|---|---|---|
| distributedtask | variablegroups | 3.1 | 7.2 | 7.1 | `{project}/_apis/{area}/{resource}/{groupId}` |
| distributedtask | variablegroups | 5.2 | 7.2 | 7.1 | `_apis/{area}/{resource}/{groupId}` |
| core | projects | 1.0 | 7.2 | 7.1 | `_apis/{resource}/{*projectId}` |

Two things worth reading off that table.

**The hardcoded versions are stale by a wide margin.** `the prior toolset` pins `5.1-preview.1` on the
variable-group update and `6.1-preview.2` on create, and sends nothing at all on the GETs. This
server released 7.1 and accepts up to 7.2. Negotiation picks 7.1 — a four-version jump, and exactly
the gap where response shapes change. That gap is the argument for the probe, now measured rather
than asserted.

**`variablegroups` has two routes with different floors.** The project-scoped route goes back to 3.1;
the organisation-scoped one only to 5.2. `the prior toolset` uses the org-scoped route for create (POST) and
the project-scoped route for update (PUT), so a single negotiated version per *resource* is wrong —
the manifest keys on `(route, method)`, not on resource name alone. Getting this wrong means picking
a version the chosen route does not accept.

## Refreshing

```powershell
$h = [System.Net.Http.HttpClientHandler]::new()
$h.Credentials = [System.Net.NetworkCredential]::new('Administrator','<password>','TEST-SERVER')
$c = [System.Net.Http.HttpClient]::new($h)
foreach ($area in 'distributedtask','core','git','wit') {
  $req = [System.Net.Http.HttpRequestMessage]::new(
           [System.Net.Http.HttpMethod]::Options, "http://10.0.0.10/DefaultCollection/_apis/$area")
  $c.SendAsync($req).GetAwaiter().GetResult().Content.ReadAsStringAsync().GetAwaiter().GetResult() |
    Set-Content "options-$area.json" -Encoding utf8
}
```

Re-capture after any server upgrade, and keep the old file — a version gap between two captures is
the cheapest `SchemaDrift` test there is.
