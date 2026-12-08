# Mildly Impressive Links

A self-hosted link-in-bio app (like Linktree) for a personal page and any number of organization pages, running at
**[mildlyimpressive.link](https://mildlyimpressive.link)**. Each page has its own address, `mildlyimpressive.link/{slug}`,
and everything is served from that one domain.

- **C# / ASP.NET Core 10**, PostgreSQL, EF Core
- Public pages are server-rendered HTML with **no JavaScript**. The editor is interactive Blazor Server with a live preview.
- **Multiple users** per page (Owner / Editor), invite links, local accounts, plus **Google**, **Microsoft Entra** or any **OIDC** provider
- **Link collections** with titles, descriptions, thumbnails, scheduling (show from / hide after), drag-to-reorder
- **Social icon row** (30+ platforms, brand or single color, top or bottom)
- **Theme editor**: background (solid, gradient, image with blur and overlay), header image, avatar shape, fonts, text colors, button style, radius, colors and shadow, layout width, presets, and custom CSS (site admins only)
- **Analytics**: views, unique visitors, clicks per link and social icon, click-through rate, referrers, devices, browsers, countries. Privacy-friendly: no cookies on public pages and no stored IPs.
- Runs as a non-root, read-only container; an [example Kubernetes deployment](deploy/example) with bundled PostgreSQL, ready for Argo CD

## Addresses

| Path | What it serves |
|---|---|
| `/{slug}` | A published page, e.g. `/justin` or `/riverside-choir` |
| `/` | A short landing page with a sign-in link |
| `/admin`, `/account/...` | The editor, user management, sign-in and account settings |
| `/go/{id}` | Click tracking, which redirects to the link's target |
| `/media/{id}` | Uploaded images |

**Slugs** are 2–40 characters long and use lowercase letters, digits and dashes. Anything the app routes is reserved
(`admin`, `account`, `go`, `media`, `signin-*` and others), along with a few names kept free for later. See
`Routing/Slugs.cs` for the full list. Requests to `/Justin` redirect to `/justin`. Page owners can change the slug under
**Settings → Address**. The old address stops working immediately, and another page can then claim it.

## Run locally

Requires Docker.

```sh
docker compose up --build
```

1. Open <http://localhost:8080/admin>.
2. Sign in as `admin@example.com` / `change-me-please`. You can override these with `BOOTSTRAP_ADMIN_EMAIL` and `BOOTSTRAP_ADMIN_PASSWORD`.
3. Create a page with the address `me`, add links, then visit <http://localhost:8080/me>.

If port 8080 is taken, use `APP_PORT=8089 docker compose up --build`.

### Dev container

Open the repo in VS Code and choose **Reopen in Container** (needs Docker and the Dev Containers extension). You get the
.NET 10 SDK, `dotnet-ef` and a Postgres 17 database. Packages are restored when the container is first created.

```sh
dotnet run --project src/MildlyImpressive.Web   # http://localhost:5085, migrates on startup
dotnet test                                     # integration tests use the dev container's Postgres
```

Sign in at <http://localhost:5085/admin> as `admin@example.com` / `change-me-please`. Postgres is also forwarded to
your machine on port 5432 (user and password: `mildlyimpressive` / `mildly-dev-password`). The database lives in its own
volume, apart from the one `docker compose up` uses. Builds inside the container write to `.build/`, so they don't
clash with an IDE on the host.

### Building and testing without a local .NET SDK

```sh
# build
docker run --rm -v "$PWD:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 dotnet build
# tests: point TEST_PG_CONNECTION at a Postgres the tests may create databases on
# (with `docker compose up` running, join its network and use the "db" service)
docker run --rm -v "$PWD:/src" -w /src --network mildly-impressive_default \
  -e TEST_PG_CONNECTION="Host=db;Database=postgres;Username=mildlyimpressive;Password=mildlyimpressive-dev-password" \
  mcr.microsoft.com/dotnet/sdk:10.0 dotnet test
```

Without `TEST_PG_CONNECTION`, the tests start their own Postgres with Testcontainers. That needs a Docker socket.

Container builds put their `obj`/`bin` under `.build/` (see `Directory.Build.props`), so they don't clash with an IDE on the host.

### Adding a migration

```sh
dotnet tool restore   # dotnet-ef, pinned in .config/dotnet-tools.json
dotnet ef migrations add <Name> --project src/MildlyImpressive.Web --output-dir Data/Migrations
```

## Configuration

All settings can come from environment variables (`Section__Key`) or `appsettings.json`.

| Setting | Default | Notes |
|---|---|---|
| `ConnectionStrings__Default` | – | Npgsql connection string. Add `GssEncryptionMode=Disable` in containers. |
| `App__BaseUrl` | request URL | Used for emailed and copied invite and reset links, e.g. `https://mildlyimpressive.link`. Set it in production. |
| `App__AllowUsersToCreatePages` | `false` | Otherwise only site admins create pages. |
| `App__TrustAllProxies` | `true` | Honour `X-Forwarded-For` and `X-Forwarded-Proto` from any proxy, such as the ingress. `X-Forwarded-Host` is never used. |
| `App__KnownNetworks` | – | Comma-separated CIDRs, e.g. `10.42.0.0/16`. When set, only proxies in these networks are trusted, and `TrustAllProxies` is ignored. |
| `Auth__BootstrapAdminEmail` | – | This account is always a site admin. |
| `Auth__BootstrapAdminPassword` | – | If set, the admin account is created at startup with this password. |
| `Auth__AllowRegistration` | `false` | Open sign-up. When off, people join through invites. |
| `Auth__EnableLocalLogin` | `true` | Set `false` to allow SSO only. |
| `Auth__Google__ClientId` / `ClientSecret` | – | Enables "Continue with Google". |
| `Auth__Microsoft__ClientId` / `ClientSecret` / `TenantId` | `common` | Enables "Continue with Microsoft" (Entra ID). |
| `Auth__Oidc__Authority` / `ClientId` / `ClientSecret` / `DisplayName` | – | Any OIDC provider (Authentik, Keycloak, Okta, …). |
| `Metrics__RawRetentionDays` | `90` | Raw events are pruned after this; daily totals are kept forever. |
| `Metrics__RollupIntervalMinutes` | `10` | How often dashboards refresh. |
| `Metrics__CountryHeader` | – | e.g. `CF-IPCountry` behind Cloudflare. |
| `Media__Path` | `/data/media` | Where uploads are stored. |
| `Media__MaxUploadBytes` | `5242880` | 5 MB. |
| `Smtp__Host` / `Port` / `Username` / `Password` / `From` | – | Enables emailed invites and self-service password reset. Without SMTP, admins copy links from the UI. |
| `Smtp__UseStartTls` | `true` | Requires encryption: TLS on port 465, STARTTLS on any other port. Set `false` only for a relay without TLS, which sends mail and credentials in plain text. |
| `Database__MigrateOnStartup` | `false` | The Kubernetes example runs `--migrate` in an init container instead. |

### SSO setup

Callback URLs (on your site's domain):

| Provider | Redirect URI |
|---|---|
| Google | `https://mildlyimpressive.link/signin-google` |
| Microsoft Entra | `https://mildlyimpressive.link/signin-microsoft` |
| Generic OIDC | `https://mildlyimpressive.link/signin-oidc` |

- **Google**: Google Cloud Console → APIs & Services → Credentials → OAuth client ID (Web application). Add the redirect URI above.
- **Entra ID**: App registrations → New registration (Web). Add the redirect URI, create a client secret, and grant `openid profile email`. Set `TenantId` to your tenant GUID to allow only your directory; leave it as `common` to allow any Microsoft account.

**Account matching rules (security).** An SSO login is linked to an existing account by email only when the provider vouches for that email:
- Google, always.
- Entra, when `TenantId` is a specific tenant.
- Any provider that sends `email_verified=true`.

Otherwise the user must sign in with their password and link the provider under **Account → Single sign-on**. This blocks the "nOAuth" class of account takeover. New accounts via SSO are created only when registration is open, through an invite link, or for the bootstrap admin or an invited email that the provider has verified.

## Deploy to Kubernetes

[`deploy/example`](deploy/example) is an example deployment: plain manifests with a `kustomization.yaml`, so Argo CD
can sync the folder as is, or you can run `kubectl apply -k`. It runs:

- The app as a Deployment. An init container runs `--migrate`, and the app has probes on `/healthz/live` and `/healthz/ready`.
- PostgreSQL 17 as a StatefulSet with its own volume ([`postgres.yaml`](deploy/example/postgres.yaml)).
- A volume for uploaded images.
- An Ingress with cert-manager TLS, written for ingress-nginx.
- An optional nightly `pg_dump` CronJob ([`backup.yaml`](deploy/example/backup.yaml), off by default).

All of it runs as non-root with a read-only root filesystem where the image allows it. Both volumes are kept if Argo CD
prunes the app.

**1. Create the secrets.** The manifests never contain passwords, so keep these out of git (or use Sealed Secrets,
External Secrets or SOPS):

```sh
kubectl create namespace mildly-impressive
kubectl -n mildly-impressive create secret generic mildly-impressive-db \
  --from-literal=POSTGRES_USER=mildlyimpressive --from-literal=POSTGRES_DB=mildlyimpressive \
  --from-literal=POSTGRES_PASSWORD="$(openssl rand -base64 24)"
kubectl -n mildly-impressive create secret generic mildly-impressive-app \
  --from-literal=Auth__BootstrapAdminEmail=you@example.com \
  --from-literal=Auth__BootstrapAdminPassword="$(openssl rand -base64 18)"
```

SSO and SMTP settings (see [Configuration](#configuration)) go in `mildly-impressive-app` too.

**2. Change the values marked `CHANGE`.** These are the image and tag in `kustomization.yaml`, the host in
`ingress.yaml`, and `App__BaseUrl` in `app.yaml`.

**3. Deploy.** Run `kubectl apply -k deploy/example`, or copy the folder into your GitOps repo and point an Argo CD
Application at it. In Argo CD you can also keep this folder as a remote base and patch it from your repo:

```yaml
# kustomization.yaml in your GitOps repo
resources:
  - https://github.com/<owner>/<repo>//deploy/example?ref=v0.1.0
images:
  - name: mildly-impressive
    newName: ghcr.io/<owner>/<repo>
    newTag: "0.1.0"
patches:
  - path: my-host.yaml # your Ingress host and App__BaseUrl
```

**Container images.** [`.github/workflows/container.yml`](.github/workflows/container.yml) runs the tests on every
push and pull request. It then builds the image and pushes it to `ghcr.io/<owner>/<repo>`:

| Trigger | Tags |
|---|---|
| Push to `main` | `latest`, `main`, `sha-<short sha>` |
| Tag `v1.2.3` | `1.2.3`, `1.2`, `sha-<short sha>` |
| Pull request | built to check it, not pushed |

To release, run `git tag v0.1.0 && git push --tags`, then set `newTag` in `kustomization.yaml` to `0.1.0`. Packages on
GHCR are private at first. Make the package public under the repo's **Packages** settings, or give the cluster an
`imagePullSecret` for `ghcr.io`. To build the image yourself instead, run `docker build -t <image>:<tag> .` and push it.

**Adding a page** needs no infrastructure changes. Create it in the admin UI and it is live at `/{slug}`.

**Using an external database:** remove `postgres.yaml` from `kustomization.yaml` and, in both containers in `app.yaml`,
replace `ConnectionStrings__Default` with a `secretKeyRef` to your own connection string.

**Scaling:** uploads use a `ReadWriteOnce` volume, so the example runs one replica. With a `ReadWriteMany` storage class
you can raise `replicas` and switch the strategy to `RollingUpdate`. Everything else (data-protection keys, metrics
rollups, salts) is stored in Postgres and safe to run on multiple replicas.

## Analytics and privacy

- A **view** is counted when the public page is rendered. A **click** is counted when a visitor follows a `/go/{id}` link, which then redirects to the target. Only ids of live links and social icons on published pages are accepted, so `/go` is not an open redirect.
- **Unique visitors** use `HMAC(daily random salt, IP + User-Agent)`. Salts are deleted after two days, after which hashes can't be linked back to anyone. IP addresses are never written to the database.
- Bots, crawlers, link-preview fetchers and prefetch requests are ignored.
- Events are queued in memory and written in batches. A background job rolls them up into daily totals every few minutes, with a Postgres advisory lock so only one replica does it.

## Project layout

```
src/MildlyImpressive.Web/
  Routing/      slug rules and reserved words
  Endpoints/    /go click redirects, /media, robots.txt
  Options/      configuration classes
  Social/       social platforms and icons
  Data/         EF Core entities, DbContext, migrations
  Services/     pages, access rules, media, invites, email
  Metrics/      recording, batching writer, rollups, queries
  Auth/         Identity, Google/Entra/OIDC, bootstrap admin
  Theming/      theme model, CSS generation (sanitized), fonts, presets
  Components/   Blazor: public page, editor, analytics, users
  Pages/        Razor Pages: sign-in, invites, account management
tests/MildlyImpressive.Tests/
deploy/example/   example Kubernetes deployment (Kustomize, Argo CD)
```

Social icons come from [Simple Icons](https://simpleicons.org) (CC0); `website`, `email`, `link` and `linkedin` are drawn locally.
