# Support

Triage, from the symptom someone reports to the thing that is actually wrong. Most of these were hit
during development, so the causes are measured rather than guessed.

> Expected to grow. Add a branch each time a new failure mode is diagnosed.

## Start here

```mermaid
flowchart TD
    S["something failed"] --> A{"what came out?"}

    A -->|"a .NET stack trace"| BUG["<b>a defect in plumb</b><br/>every expected error derives from<br/>PlumbException and prints one line.<br/>A stack trace means an unhandled path."]
    A -->|"plumb: ... one line"| MSG{"which message?"}
    A -->|"nothing, it hangs"| HANG["check --tui was not passed<br/>into a pipe, and that the server<br/>address is reachable at all"]
    A -->|"wrong or missing rows"| ROWS["see: wrong data, not an error"]

    MSG -->|"no value for --devops"| CFG["neither the flag nor<br/>$PLUMB_DEVOPS was set.<br/>There is no default, on purpose."]
    MSG -->|"unauthorized (401)"| U["see: a 401"]
    MSG -->|"forbidden (403)"| F["authenticated, not permitted.<br/>An account permission, not a scope."]
    MSG -->|"not found (404)"| NF["see: a 404"]
    MSG -->|"request failed (400)"| B4["see: a 400 on a write"]
    MSG -->|"cannot reach the server"| NET["DNS, port, or firewall.<br/>Not an auth problem."]
    MSG -->|"--auth X needs ..."| AUTH["the mode was named explicitly<br/>and its credentials are missing.<br/>It will not fall back."]

    style BUG fill:#8b2c2c,color:#fff
```

## A 401

**Azure DevOps returns 401 for two different problems, and the status code cannot tell them apart.**
This is why the message names both.

```mermaid
flowchart TD
    A["unauthorized (401)"] --> B{"do other calls<br/>with the same credentials work?"}
    B -->|"no, everything 401s"| C["the credentials are wrong,<br/>or the wrong mode was chosen"]
    B -->|"yes, only some calls 401"| D["<b>the token is valid and lacks a scope</b>"]

    C --> C1{"--auth integrated?"}
    C1 -->|yes| C2["only works domain-joined.<br/>A workgroup server will never<br/>accept it. Use --auth ntlm."]
    C1 -->|no| C3["check the token has not expired,<br/>and that it was created by the<br/>account you think it was"]

    D --> D1["variable groups need<br/>vso.variablegroups_read.<br/>Code, boards and build scopes<br/>do not cover them."]
```

Measured: a PAT scoped to Code, Work Items and Build reads projects and repositories fine and returns
**401** — not 403 — on variable groups. An error message saying "check your credentials" sends people
down the wrong path when the credentials are perfect.

## A 404

Almost always the URL shape, not a missing resource.

```mermaid
flowchart TD
    A["not found (404)"] --> B{"which target?"}
    B -->|on-premises| C["http://host/DefaultCollection<br/>--collection DefaultCollection"]
    B -->|cloud| D["https://dev.azure.com/{org}<br/>--collection {org}"]
    C --> E{"does the failing URL in the<br/>error contain the collection?"}
    D --> E
    E -->|no| F["<b>a route is missing a segment</b><br/>every route is<br/>/{organization}/{project}/_apis/...<br/>— one that is not, is a bug"]
    E -->|yes| G["the project or group really<br/>does not exist there"]

    style F fill:#8b2c2c,color:#fff
```

Both failure modes on that left branch were real: the update route was declared without the
collection segment and 404'd every write, and `variable replace` passed a null organisation so
`/{organization}/_apis/projects` rendered as `/projects`. `--show-api-version` prints the URL that
was actually sent, which is the fastest way to see it.

## A 400 on a write

```mermaid
flowchart TD
    A["request failed (400)<br/>on a PUT or POST"] --> B["run with --show-api-version<br/>and note the version used"]
    B --> C{"message mentions a<br/>field or 'not valid'?"}
    C -->|yes| D["<b>the server wants a newer shape<br/>than our DTO carries</b>"]
    C -->|no| E["check the api-version is<br/>within the route's range<br/>(OPTIONS /_apis/{area})"]
    D --> F["retry the same body at an<br/>older api-version"]
    F --> G{"does the older one work?"}
    G -->|yes| H["pin that endpoint in<br/>EndpointManifest, with a comment<br/>naming what unpins it"]
    G -->|no| I["the DTO genuinely needs<br/>the new field"]
```

This is schema drift in the *request* direction, and it is why the manifest holds a version list per
endpoint rather than one negotiated number. `variablegroups.update` at `7.1` returns
`"Project information name is not valid for variable group"` because 7.1 wants
`variableGroupProjectReferences`; the identical body returns 200 at `5.1-preview.1`.

## `doctor` exited 2

Schema drift: a version this server advertises **and accepts** returned a body that no longer
deserializes into our model. Only `--deep` finds this — tier 1 asks what is supported and gets a
truthful answer, and the answer is still unusable.

```mermaid
flowchart TD
    A["doctor --deep exits 2"] --> B["read the DRIFT row:<br/>endpoint and version"]
    B --> C["call that endpoint at that<br/>version by hand, read the body"]
    C --> D{"what changed?"}
    D -->|"a field we require is gone"| E["the model is stale"]
    D -->|"a shape changed<br/>(array became object)"| F["the model is stale"]
    D -->|"nothing obvious"| G["check the serializer options —<br/>the probe deliberately uses the<br/>same ones as the real client"]
    E --> H{"is an older version clean?"}
    F --> H
    H -->|yes| I["pin the endpoint in<br/>EndpointManifest, comment<br/>what unpins it"]
    H -->|no| J["update the DTO"]
```

Drift stops the search rather than falling back to an older version that happens to parse. Reporting
`ok` against a lower version would hide that the version otherwise chosen is broken.

## Wrong data, not an error

```mermaid
flowchart TD
    A["the output looks wrong"] --> B{"what kind of wrong?"}
    B -->|"a secret value was printed"| SEC["<b>report it as a defect</b><br/>secrets are masked in every<br/>renderer and excluded from<br/>the TUI filter"]
    B -->|"a group is missing"| M["the name may not fit<br/>&lt;App&gt;_&lt;Env&gt;_&lt;Server&gt;.<br/>Non-conforming names are valid<br/>and must still match."]
    B -->|"a table where JSON was wanted"| FMT["stdout was a terminal.<br/>Piping switches to JSON<br/>automatically; --format forces it."]
    B -->|"the version number looks stale"| VER["a release tag was not<br/>backmerged. See MAINTENANCE.md."]

    style SEC fill:#8b2c2c,color:#fff
```

## Diagnostics to attach to a report

```bash
plumb --version
plumb <the failing command> --show-api-version -v d
tail -50 plumb.log
```

`-v d` writes debug detail to `plumb.log`, including the URL of every request. The log never contains
a token: the logging handler sits above the authenticating handler, so it sees the request before the
credential is attached. That ordering is a security boundary — if a token ever appears in a log,
that is a defect worth reporting on its own.
