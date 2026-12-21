# Website and reports API

The project site, and the service the app sends reports to (only when the player asks it to). Everything here is in `src/RommClient.*`
and `tests/RommClient.*`; the desktop app does not depend on any of it.

| Project | What it is |
|---|---|
| `RommClient.Web` | The public website: a Blazor Web App using static server rendering (no JavaScript needed). Home, Download, Feedback form, Privacy. The Download page reads the same `releases.json` the app uses to look for updates (see below). |
| `RommClient.Api` | A minimal API. Takes error reports, feedback and problem reports; stores them in PostgreSQL; opens problem reports as GitHub issues. |
| `RommClient.Contracts` | The report formats and their size limits, shared by the website, the API and (next) the app. Its JSON is source-generated, so the app, which is built ahead of time, can use it. |
| `RommClient.ServiceDefaults` | Aspire's shared settings: health checks, telemetry, service discovery and resilient HTTP clients. |
| `RommClient.AppHost` | Aspire: runs the website and the API for local development, in Docker. The database is the PostgreSQL server you point it at. |
| `tests/RommClient.Api.Tests`, `tests/RommClient.Web.Tests` | Tests that run in memory (SQLite instead of PostgreSQL, a fake GitHub and a fake clock). They need no Docker. |

## Running it locally (Aspire, all in Docker)

You need Docker running. Then:

```bash
dotnet run --project src/RommClient.AppHost
```

Aspire builds the API and the website from their Dockerfiles, starts them on one Docker network and opens its dashboard (resources, logs,
traces, metrics). The website is on <http://localhost:5090> and the API on <http://localhost:5080>.

**The database is an existing PostgreSQL server (15 or newer), not a container.** Create an empty database and a user that owns it (the
API creates its own tables when it starts, so the user needs to own the database), then give the AppHost the connection string as a user
secret. It is kept outside the repository and never committed:

```bash
dotnet user-secrets set "ConnectionStrings:reports" "Host=<server>;Port=5432;Database=<database>;Username=<user>;Password=<password>;Gss Encryption Mode=Disable" --project src/RommClient.AppHost
```

The AppHost stops with a message saying so if that secret is missing. (The server must accept connections from the machine that runs
Docker: check `pg_hba.conf` and the firewall.)

To also have problem reports opened as GitHub issues while developing, give the AppHost a token. It is passed to the API container only:

```bash
dotnet user-secrets set "GitHub:Token" "<token>" --project src/RommClient.AppHost
```

Without one, reports are stored and issues wait (they are opened later if a token is added).

To also send the API's and the website's logs and traces to Seq, give the AppHost the server and a Seq API key for each app (an app
without a key sends nothing there). The apps run in containers, so use Seq's machine name or address, or `host.docker.internal` for a
Seq server on this machine, not `localhost`:

```bash
dotnet user-secrets set "Seq:ServerUrl" "http://<seq server>:5341" --project src/RommClient.AppHost
dotnet user-secrets set "Parameters:seq-api-key-api" "<key>" --project src/RommClient.AppHost
dotnet user-secrets set "Parameters:seq-api-key-web" "<key>" --project src/RommClient.AppHost
```

## The pages, colours, icons and screenshots

Pages: Home (about the app), Features, Platforms, Getting started (with a short FAQ), Download, Feedback and Privacy.

**Colour theme.** The site follows the device's light or dark setting by default. The header button cycles Auto, Light and Dark; the choice is
kept in the browser (`localStorage`) and applied by `wwwroot/theme.js` in the page head so there is no flash. The colours are CSS variables at
the top of `wwwroot/app.css`.

**Icons.** The site's icons are made from the app's own icon (`src/RommFrontend.Desktop/Assets/app-1024.png`). To remake them:

```powershell
./tools/make-web-icons.ps1
```

**Screenshots.** The pictures in `wwwroot/img/screens` are the real app drawn headlessly on a made-up library
(`tests/RommFrontend.Desktop.Tests/DemoLibrary.cs`: invented games, covers and people, so nothing real is shown), shown as with an Xbox pad
(A, B, X, Y and the shoulder buttons in the hints, not keyboard keys). Remake them after the app's screens change; use an absolute path, since the
tests run from their own output folder:

```powershell
$env:ROMM_WEBSITE_SCREENSHOTS = "$PWD\src\RommClient.Web\wwwroot\img\screens"
dotnet test tests/RommFrontend.Desktop.Tests --filter WebsiteScreenshots
```

To use a real library instead of the made-up one, also set `ROMM_WEBSITE_REAL_DATA` to the data folder of an install that has synced
(the folder with `library.json` and `covers`, for example `...\data` next to a portable build, or `%LOCALAPPDATA%\RomM-Client`):

```powershell
$env:ROMM_WEBSITE_REAL_DATA = "C:\path\to\data"
```

The pictures then show that library's real platforms, games, descriptions, covers and progress. Only `library.json`, the cached covers, which
games are downloaded and the play history are read (nothing is sent anywhere, and no login is needed). The people ("Alex", "Sam",
"Jordan"), the server address (`romm.example.org`) and every setting stay the made-up ones, so nothing that names the real server or its owner
is shown. Only cover pictures are ever copied, and with a real library the invented people get no picture at all (the app shows its own
initial-letter circles), so a real profile picture can never appear. The platform and game pictured are chosen from the library: PlayStation 3 when it has games (its options include game updates),
otherwise the platform with the most covers. The Collections picture is made only when the library has collections; otherwise it is left as it was.

Besides the pages of the app, `WebsiteScreenshots` also makes `controller` (the controller screen), `emulator-updates` (the screen that lists newer emulators), `checking` (the "Checking emulators" sign) and `report` (the first step of Report a problem). Make just those with `--filter "FullyQualifiedName~WebsiteScreenshots&(FullyQualifiedName~ControllerMapping|FullyQualifiedName~EmulatorUpdates|FullyQualifiedName~CheckingEmulators|FullyQualifiedName~ReportAProblem)"`.

The tests check that every picture, script and stylesheet a page points at exists.

## The Download page

It reads `releases.json` (kept by the *Update list* workflow on the `release-list` branch and, for older versions, in the old releases repository: after every release, every hour, or by hand) and
offers **the latest normal release** and **a newer pre-release** if there is one newer than that release; with no normal release yet it
offers just the newest pre-release. The newest is found by **version number** (semantic versioning: `1.0.0` is newer than `1.0.0-rc.2`,
which is newer than `1.0.0-rc.1`, and `0.10.0` is newer than `0.9.0`), never by its place in the list, and whether a release is a
pre-release comes from its GitHub flag. A draft, a release with no installer or AppImage, and a tag that is not a version are ignored.

A new release shows up within about ten minutes: the list file is rewritten when the release is published, GitHub's file cache can hold
the old one for up to five minutes, and the website keeps its answer for three. If the list can't be read the page keeps showing the last
answer it had, and with none it links to the releases page.

## The API

All three endpoints take JSON, need no login, and answer `201` with `{ "id": "...", "issueUrl": "..." }` (`issueUrl` only for problem
reports once GitHub has taken them). There is no way to read a report back.

| Endpoint | Body | Stored as |
|---|---|---|
| `POST /api/reports/errors` | `ErrorReport`: client info, title, message, optional details, platform, emulator, note | Error |
| `POST /api/reports/feedback` | `FeedbackReport`: client info, optional rating 1-5, message, optional contact email | Feedback |
| `POST /api/reports/issues` | `IssueReport`: client info, title, description, optional steps, optional details, optional contact email | Issue, and opened on GitHub |

Refusals are `400` (with the problem field by field), `413` (more than 128 KB), or `429` with `Retry-After` (see below). The formats and
limits are in `src/RommClient.Contracts/ReportLimits.cs`. `GET /health` and `/alive` answer for Docker and Aspire.

**Protection.** The endpoints are public, so: one address may send 10 reports per 10 minutes (`Reports:RateLimitPerWindow`,
`Reports:RateLimitWindowMinutes`); requests over 128 KB are refused; every field is checked and cleaned (control characters removed, a
long log keeps its end); the address is used only for the limit and never stored; reports are deleted after 90 days
(`Reports:RetentionDays`, 0 keeps everything). Behind a reverse proxy set `Reports__TrustForwardedHeaders=true` so the limit sees the real
sender, but only when the API can be reached through the proxy alone.

**References.** Every report is given a short reference of two groups of four capital letters and digits (such as `K7QM-2XDF`; no I, O, 0 or 1) when it is stored, a unique column on the `reports` table. The player is shown it, and the GitHub issue quotes it. Reports stored before references existed have none (the app and the website work one out from the report's id when the service does not send one).

**GitHub issues.** A problem report is opened as an issue in `GitHub:Repository` (default `stevejackson80/RomM-Client`) labelled
`reported-from-client`, and lists the area, emulator and platform the player chose. What the player typed cannot mention anyone, link to other issues or add markup, a log goes in a code block, and
the contact email is never put in the issue. If GitHub is down or no token is set the report is stored and a background job retries
(2, 4, 8... minutes, up to 6 hours between tries, 12 tries); a refusal that will not change (a bad token) marks it failed and the report
stays in the database. The token needs **Issues: read and write** on that one repository.

**Database.** PostgreSQL, through EF Core migrations that run when the API starts (`src/RommClient.Api/Data/Migrations`). After a model
change add a migration with the pinned tool:

```bash
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project src/RommClient.Api --output-dir Data/Migrations
```

Read the reports with any PostgreSQL client (the table is `reports`), for example
`psql "Host=<server> dbname=<database> user=<user>"` and `select * from reports order by "CreatedAt" desc;`.

## The app's side

The app (`RommFrontend.Core/Reports`, `RommFrontend.Desktop/Services/ReportingFlow.cs`) sends reports only when the player asks, after
showing them exactly what will go. `ReportService` builds the three report types, cuts them to the limits in `ReportLimits`, takes what
is personal out of every text (`Redactor`: profile and folder names, user names, computer name, server address, passwords and tokens,
email addresses, private network addresses) and posts them as source-generated JSON, so it works in the ahead-of-time build (the
`tools/AotSmoke` check covers it). `ActivityLog` is a short in-memory list of events (a game starting, a sync, a failure) that a problem
report can attach if the player chooses.

Reports go to `https://api-romm-client.ijacks.co.uk` (`ReportService.DefaultUrl`). The `ReportsUrl` setting in `app.json` overrides it
(`http` is accepted only for this computer: to try the app against the local Aspire stack set `"ReportsUrl": "http://localhost:5080"`),
and `"ReportsUrl": "off"` turns reporting off, so the app offers no way to send anything.

## Publishing the images to the local registry

The API and the website each have a `LocalRegistry` publish profile (`src/RommClient.*/Properties/PublishProfiles/LocalRegistry.pubxml`)
that builds the project as a container image, with the .NET SDK's own container support (no Dockerfile involved), and pushes it to the
Docker registry on `192.168.2.17:5000`:

| Project | Image |
|---|---|
| `RommClient.Api` | `192.168.2.17:5000/romm-client-api` |
| `RommClient.Web` | `192.168.2.17:5000/romm-client-web` |

Each image gets two tags: `latest`, and the date and time of the publish (for example `20261115.1601`), to roll back to.

- **Visual Studio:** right-click the project, Publish, choose **LocalRegistry**.
- **Both at once:** `./deploy/publish-images.ps1` (or `./deploy/publish-images.sh`).
- **One project:** `dotnet publish src/RommClient.Api -p:PublishProfile=LocalRegistry` (and the same for `RommClient.Web`).

The registry is plain HTTP, and the SDK only talks to a plain HTTP registry on another address if it is told to: set the environment
variable `SDK_CONTAINER_INSECURE_REGISTRIES=192.168.2.17:5000` (the scripts do this for their own run; set it yourself, for example as a
user variable, for Visual Studio and for `dotnet publish`). To try a profile without pushing, add
`-p:ContainerArchiveOutputPath=image.tar.gz` and the image is written to that file instead.
The scripts read the registry's address from each profile's `ContainerRegistry`.

The images are equivalent to the ones the Dockerfiles build (a non-root user, port 8080). To run them from the registry instead of
building from source, the Docker host that pulls them must list the registry under `insecure-registries` in its `daemon.json` (it is
plain HTTP), and the compose services use `image: 192.168.2.17:5000/romm-client-api:latest` (and `romm-client-web`) in place of `build:`.

## Deploying (Docker on your own server)

```bash
cd deploy
cp .env.example .env     # set REPORTS_DB_CONNECTION, and GITHUB_TOKEN if you want issues opened
docker compose up -d --build
```

This starts the API and the website (the database is the PostgreSQL server in `REPORTS_DB_CONNECTION`). Both are published on
`127.0.0.1` only (ports 5090 for the website and 5080 for the API): put your reverse proxy in front, with HTTPS. The site is
`romm-client.ijacks.co.uk` and the API is `api-romm-client.ijacks.co.uk` (the app sends reports to the second; the website's feedback form
reaches the API directly over the Docker network, not through the proxy).

If PostgreSQL is not answering yet, the API waits for it (up to ten minutes) before it starts, and a command cut off by the server
restarting is tried again. While it waits, its port takes no connections, so the reverse proxy answers 502 for the API.

To send both apps' logs and traces to Seq, set `SEQ_SERVER_URL` and a Seq API key for each (`SEQ_API_KEY_API`, `SEQ_API_KEY_WEB`) in
`.env`. Inside the containers `localhost` is the container itself: give Seq's address on the network, or `http://host.docker.internal:5341`
for a Seq server on the same machine (the compose file maps that name to the host). Over `http` the key and the logs cross the network
in plain text, so use an `https` address unless Seq is on the same machine.

A minimal nginx example:

```nginx
server {
    server_name romm-client.ijacks.co.uk;
    # (listen 443 ssl; certificates ...)
    location / { proxy_pass http://127.0.0.1:5090; proxy_set_header Host $host; proxy_set_header X-Forwarded-For $remote_addr; proxy_set_header X-Forwarded-Proto $scheme; }
}

server {
    server_name api-romm-client.ijacks.co.uk;
    # (listen 443 ssl; certificates ...)
    client_max_body_size 128k;    # the API refuses anything larger
    location / { proxy_pass http://127.0.0.1:5080; proxy_set_header Host $host; proxy_set_header X-Forwarded-For $remote_addr; proxy_set_header X-Forwarded-Proto $scheme; }
}
```

The API's rate limit looks at `X-Forwarded-For`, so the proxy must set it (as above) and nothing but the proxy may reach ports 5080
and 5090 (they are bound to `127.0.0.1` for this reason).

Back up that database as you would any other. Update with `git pull` and `docker compose up -d --build`.

## Privacy

What the website and the app promise about reports is on the Privacy page (`/privacy`). Keep that page true: if a report starts to
carry something new, change the page in the same change.
