# Usage

How a `plumb` invocation actually flows, from arguments to output. Diagrams are the contract; the
prose only covers what a diagram cannot say.

> These diagrams are expected to change as `doctor` and `repo init` land. Update them in the same
> commit as the behaviour, not afterwards.

## The shape of every invocation

```mermaid
flowchart TD
    A["plumb &lt;command&gt; [flags]"] --> B{"server and collection<br/>resolved?"}
    B -->|"--devops / $PLUMB_DEVOPS"| C{"credentials<br/>resolved?"}
    B -->|neither| BX["exit 1<br/><i>names the flag AND the variable</i>"]

    C -->|"--auth auto"| D["pat, then ntlm,<br/>then integrated"]
    C -->|"--auth pat / integrated / ntlm"| E{"has what<br/>that mode needs?"}
    E -->|no| EX["exit 1<br/><i>never falls through<br/>to another identity</i>"]
    E -->|yes| F
    D --> F["build the request"]

    F --> G["api-version from the manifest,<br/>keyed on route + method"]
    G --> H["HTTP"]
    H --> I{"response"}
    I -->|2xx| J{"stdout is<br/>a terminal?"}
    I -->|"401 / 400 / 404"| IX["exit 1<br/><i>one line, never a stack trace</i>"]

    J -->|yes| K["--format, default table"]
    J -->|"no (piped)"| L["json, regardless of --format default"]

    K --> M["secrets masked"]
    L --> M
    M --> N["exit 0"]

    style BX fill:#8b2c2c,color:#fff
    style EX fill:#8b2c2c,color:#fff
    style IX fill:#8b2c2c,color:#fff
    style N fill:#1f5c2e,color:#fff
```

Three branches in that diagram are deliberate design, not incidental:

- **No default server.** A built-in address turns a typo into a silent query against somebody else's
  server. The error names both the flag and the environment variable, because an error that names
  one of two ways to fix it is half an error.
- **An explicit `--auth` mode never falls through.** A caller who asks for a token and quietly gets
  their Windows identity is authenticated as the wrong principal, and finds out from someone else's
  audit log.
- **Piping forces JSON.** A table full of padding is not what a pipe wants, and a TUI must never open
  where nothing can read it.

## The three authentication modes

```mermaid
flowchart LR
    subgraph pat["--auth pat"]
        P1["--pat / $PLUMB_PAT"] --> P2["Authorization: Basic<br/>base64(':' + token)"]
    end
    subgraph int["--auth integrated"]
        I1["current Windows identity"] --> I2["handler answers<br/>the 401 challenge"]
    end
    subgraph ntlm["--auth ntlm"]
        N1["--user DOMAIN\USER<br/>--password / $PLUMB_PASSWORD"] --> N2["NetworkCredential,<br/>negotiated on 401"]
    end

    P2 --> W["works: cloud, and on-prem<br/>with PATs enabled"]
    I2 --> X["works: caller domain-joined<br/>to the server's domain"]
    N2 --> Y["works: anywhere,<br/>workgroup included"]
```

`integrated` exists for the client's domain-joined network. `ntlm` exists because the test server is
a workgroup machine and nothing else reaches it — it is a first-class mode, not a workaround.

A PAT is a request header; the other two are handler-level credentials that answer a challenge. That
is why `IAuthenticator` has both `Configure(handler)` and `Apply(headers)`: a single "add a header"
hook could not express the second kind.

## `variable replace`, step by step

The only command that writes. The guard rails are the point.

```mermaid
sequenceDiagram
    participant U as user
    participant P as plumb
    participant S as Azure DevOps

    U->>P: variable replace AiTags -n disabled
    alt no tty and no --yes
        P-->>U: exit 1 — refusing to replace<br/>(before any request is issued)
    end
    P->>S: GET projects
    P->>S: GET variablegroups (per project, paged)
    S-->>P: matching groups
    P-->>U: print the plan, secrets masked
    alt --yes
        Note over P: proceed
    else interactive
        P-->>U: Apply to all N? [y/N]
        U->>P: anything other than "y"
        P-->>U: exit 0 — nothing changed
    end
    P->>S: PUT variablegroups/{id} (api-version 5.1-preview.1)
    S-->>P: 200 per group
    P-->>U: Updated N of N variable groups
```

Two details that look like fussiness and are not:

- **The refusal happens before the first request.** A mutation with nothing to confirm at and no
  `--yes` never reaches the network.
- **Only an exact `y` proceeds.** `yes`, empty input, and end-of-input all mean no. The default on
  a bulk write is "do nothing".

## Seeing which api-version was used

```bash
plumb variable search AiTags --show-api-version
```

```
api-version  projects.list                7.1              GET (Read)
api-version  variablegroups.list          7.1              GET (Read)
api-version  variablegroups.update        5.1-preview.1    PUT (Write)
```

One line per endpoint on stderr, not per request — a paged search issues a request per page and
repeating the line is noise. An endpoint the manifest does not describe reports
`(not in manifest) pass-through` and is left untouched rather than guessed at.

The third line is pinned below the server's released version on purpose. See
[`SUPPORT.md`](SUPPORT.md#a-400-on-a-write).
