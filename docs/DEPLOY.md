# Deploying FleetDesk

FleetDesk is one ASP.NET Core 8 process with an SQLite file, so it runs anywhere a container runs. Nothing below has been deployed yet; these are the steps I would follow.

## Settings

All settings are environment variables (double underscore = nesting). Never put real passwords in `appsettings.json`.

| Variable | Purpose |
|---|---|
| `FleetDesk__AdminEmail`, `FleetDesk__AdminPassword` | Admin account, created on first start |
| `FleetDesk__StaffEmail`, `FleetDesk__StaffPassword` | Optional desk staff account |
| `ConnectionStrings__Fleet` | SQLite connection string. The image uses `Data Source=/data/fleetdesk.db` |
| `FleetDesk__TrustProxy` | `true` behind a reverse proxy that terminates HTTPS, so cookies get the Secure flag |
| `FleetDesk__EnableSwagger` | `false` to hide `/swagger` in production |
| `FleetDesk__LoginRequestsPerMinute` | Login rate limit per IP (default 10) |
| `ASPNETCORE_URLS` | Listen address. The image uses `http://+:8080` |

## 1. Docker on your own machine

```bash
cp .env.example .env          # then fill in the two passwords
docker compose up --build
```

Open http://localhost:8080. Data is kept in the `fleetdesk-data` volume. `docker compose down -v` deletes it.

## 2. A small Linux VM (any cloud free tier)

1. Create an Ubuntu VM and open ports 80 and 443 only (SSH limited to your IP).
2. Install Docker: `curl -fsSL https://get.docker.com | sh`.
3. Copy the repo, create `.env`, set `FLEETDESK_TRUST_PROXY=true`, run `docker compose up -d --build`.
4. Put Caddy in front for automatic HTTPS, for example `caddy reverse-proxy --from fleetdesk.example.com --to localhost:8080`.
5. Back up the volume regularly, for example a nightly `docker run --rm -v fleetdesk-data:/data -v $PWD:/backup alpine tar czf /backup/fleetdesk-$(date +%F).tgz /data`.

## 3. Render (free plan, Docker)

1. Create a Render account and choose **New > Blueprint**, then pick this repository. Render reads `render.yaml`.
2. Type the admin and staff emails and passwords when asked (they are stored by Render, not in git).
3. Deploy. Render checks `/api/health`.

The free plan has no persistent disk, so the database starts empty on each deploy or restart. That is acceptable for a demo with made-up data.

## 4. Azure App Service for Containers

1. Push the image to a registry (`docker build -t <registry>/fleetdesk . && docker push ...`).
2. Create a Linux Web App for Containers pointing at the image, set `WEBSITES_PORT=8080`.
3. Add the settings above under Configuration, with `FleetDesk__TrustProxy=true`.
4. Mount an Azure Files share at `/data` if bookings must survive restarts.

## Before a real launch

- Swap SQLite for PostgreSQL or SQL Server if more than one instance will run.
- Turn off Swagger or put it behind the admin role.
- Add real payment handling (currently none) and email confirmations.
