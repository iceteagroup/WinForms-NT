# WinForms-NT applications on a container host

`deploy/Dockerfile` builds an image that serves WinForms-NT applications to browsers with `winforms-nt serve`
([docs/REMOTE.md](../docs/REMOTE.md)): one process per browser session, the pixels and the input over a WebSocket.
By default it has the Northwind dashboard at `/northwind/`, Relay CRM at `/relaycrm/` and OxyPlot's Windows Forms
example browser at `/oxyplot/`; the root lists them. OxyPlot's is a third-party application built unmodified from
its sources (pinned commit, MIT) against Microsoft's Windows Forms, by
`tests/binary-compat/third-party/fetch-and-build.sh`, and run as a binary ([docs/BINARY-COMPAT.md](../docs/BINARY-COMPAT.md));
`--build-arg THIRD_PARTY=""` leaves it out. The
host's proxy gives the `https://` address that browsers need (a session is bound to a key of the page, which only a
secure context has).

The image is about 195 MB (80 MB to download): Alpine, the .NET runtime, ICU, the runner and the applications
without the native libraries of the other platforms. `serve` takes about 55 MB and each open session 100 to 150 MB:
1 GB of memory holds about six sessions at once.

| Variable | Meaning |
|---|---|
| `WINFORMS_NT_TOKEN` | The pages need `?token=<it>`. Unset: anyone with the address can start sessions (a public demo) |
| `WINFORMS_NT_SESSIONS` | At most this many sessions of each application at once (10) |
| `PORT` | The port to listen on (8080; Railway sets it) |

Other applications of the repository: the build argument `APPS`, a list of `<path>=<folder of a project>`, such as
`APPS="crm=samples/RelayCrm"` (one application alone is served at the root). Applications that do not reference the
remote backend get the runner's copy.

Keep **one instance**: the sessions live in it, and a second instance behind the same address would not have them.

## Docker (any host)

From the repository's root:

```sh
docker build -f deploy/Dockerfile -t winforms-nt-apps .
docker run -p 8080:8080 -e WINFORMS_NT_TOKEN=<secret> winforms-nt-apps
```

Then `http://localhost:8080/?token=<secret>` (localhost is a secure context; any other address needs HTTPS in front).

## Fly.io

With [flyctl](https://fly.io/docs/flyctl/install/), from the repository's root:

```sh
fly auth login
fly apps create <name>
fly secrets set WINFORMS_NT_TOKEN=<secret> -a <name>
fly deploy . --config deploy/fly.toml --dockerfile deploy/Dockerfile -a <name> --ha=false
```

Then `https://<name>.fly.dev/?token=<secret>`. `--ha=false` keeps one machine. The machine stops when nobody is
connected and starts again on the next visit (`auto_stop_machines`), which ends the sessions left open; set
`min_machines_running = 1` and `auto_stop_machines = "off"` in `deploy/fly.toml` to keep it running. For more
sessions, raise `memory` and `WINFORMS_NT_SESSIONS` there.

## Railway

1. New project → Deploy from GitHub repo → this repository.
2. In the service's Settings, set **Config file path** to `deploy/railway.json` (it builds `deploy/Dockerfile`).
3. Variables: `WINFORMS_NT_TOKEN=<secret>`.
4. Settings → Networking → Generate Domain, then open `https://<domain>/?token=<secret>`.

Railway sets `PORT`; the image listens on it.

## Without Docker

`serve` itself takes several applications, each under its path, on one port:

```sh
winforms-nt serve --app /northwind=Northwind.dll --app /relaycrm=RelayCrm.dll
```

## If the page does not start

- **"This address needs its token"**: add `?token=<secret>` (the value of `WINFORMS_NT_TOKEN`).
- **"Another site cannot open a session here"**: a proxy changed the `Host` header; the page's origin must match it.
- **"The server is busy"**: the application has `WINFORMS_NT_SESSIONS` sessions already.
- **The page waits without a session in plain `http://` on another address**: the page needs HTTPS.
