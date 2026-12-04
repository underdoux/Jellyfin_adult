# PhoenixAdult

A Jellyfin metadata provider for adult videos. It fills in titles, summaries, studios, release dates, genres, performers and artwork by pulling them from the original sites, including JAV through JAVLibrary.

[![Current Release](https://img.shields.io/github/v/release/underdoux/Jellyfin_adult)](https://github.com/underdoux/Jellyfin_adult/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/underdoux/Jellyfin_adult/build.yml?branch=main)](https://github.com/underdoux/Jellyfin_adult/actions/workflows/build.yml)
[![License](https://img.shields.io/github/license/underdoux/Jellyfin_adult)](./LICENSE)

------------

## Requirements
- **Jellyfin 12.0 or newer.** Older servers (10.x) are not supported by this build.
- Optional: [FlareSolverr](https://github.com/FlareSolverr/FlareSolverr) for sites behind Cloudflare, such as JAVLibrary.

## Install

### From the plugin repository (recommended)
1. Dashboard → **Plugins** → **Repositories** → **+**, then add:
   ```
   https://raw.githubusercontent.com/underdoux/Jellyfin_adult/main/manifest.json
   ```
2. Open the **Catalog**, install **PhoenixAdult** and restart Jellyfin.
3. Updates appear in the same place whenever a new release is published.

### Manual
1. Download `Jellyfin.Plugin.PhoenixAdult_<version>.zip` from the [latest release](https://github.com/underdoux/Jellyfin_adult/releases/latest).
2. Extract it into `<jellyfin data>/plugins/PhoenixAdult/`. The folder should contain `Jellyfin.Plugin.PhoenixAdult.dll` and `meta.json`.
3. Restart Jellyfin.

### Enable it for a library
Dashboard → **Libraries** → your library → **Manage Library**: tick **PhoenixAdult** under *Metadata downloaders* and *Image fetchers* for Movies, and move it to the top. Then run **Refresh Metadata** → *Replace all metadata* on the library.

## Configuration
Dashboard → **Plugins** → **PhoenixAdult**.

| Setting | What it does |
|---|---|
| FlareSolverr URL | Address of your FlareSolverr instance (default `http://localhost:8191/`). Needed for Cloudflare-protected sites. |
| Proxy | SOCKS5 proxy for all requests, optionally with login. The same proxy is passed to FlareSolverr. |
| Use file path | Also look at folder names to find the site, e.g. `Blacked/2018-12-11 - The Real Thing.mp4`. |
| Default site name | Site to assume when the file name does not start with one. |
| MetadataAPI token | Token for [metadataapi.net](https://metadataapi.net), used as a fallback when no site matches. |
| Disable actors / genres | Skip performers or genres. |
| Disable image validation / size | Skip checking that images exist and reading their size (faster, less accurate). |
| Disable auto identify | Only use matches you pick yourself via *Identify*. |
| Actor name source, JAV naming style, genre sorting | How names and genres are cleaned up. |

### FlareSolverr (for JAVLibrary)
JAVLibrary answers plain requests with a Cloudflare challenge. Run FlareSolverr next to Jellyfin, for example with Docker:

```
docker run -d --name flaresolverr -p 8191:8191 --restart unless-stopped ghcr.io/flaresolverr/flaresolverr:latest
```

Then set the FlareSolverr URL in the plugin settings (use the container name or host IP instead of `localhost` if Jellyfin runs in another container).

## Scheduled tasks
Found under Dashboard → **Scheduled Tasks** → *PhoenixAdult*.

| Task | Default schedule | Purpose |
|---|---|---|
| Update Database | On startup and every 24 h | Downloads the latest site, actor and genre lists from this repository's `data/` folder. A bundled copy is used until the first download succeeds. |
| Cleanup Actors | Sundays 12:00 | Re-applies actor name cleanup to existing items. |
| Cleanup Genres | Sundays 12:00 | Re-applies genre cleanup to existing items. |
| Add Collection | Sundays 12:00 | Creates a collection per studio. |
| Cleanup Service Data | Every 24 h | Removes expired site tokens and old debug logs. |

## File naming

### Western sites
Start the file name with the site name:
- `SiteName - YYYY-MM-DD - Scene Name.ext`
- `SiteName - Scene Name.ext`
- `SiteName - YYYY-MM-DD - Actor(s).ext`
- `SiteName - Actor(s).ext`

Examples:
- `Blacked - 2018-12-11 - The Real Thing.mp4`
- `Blacked - Hot Vacation Adventures.mp4`
- `Blacked - 2018-09-07 - Alecia Fox.mp4`
- `Blacked - Alecia Fox Joss Lescaf.mp4`

Some sites have no search. Use a SceneID or direct URL instead, either in the file name or with *Identify* in Jellyfin. See the [manual search guide](./docs/manualsearch.md).
- `SiteName - YYYY-MM-DD - SceneID.ext`
- `SiteName - SceneID.ext`
- `SiteName - SceneID - Scene Name.ext`

Examples:
- `EvilAngel - 2016-10-02 - 119883` (from `https://www.evilangel.com/en/video/Allie--Lilys-Slobbery-Anal-Threesome/119883`)
- `MomsTeachSex - 314082` (from `https://momsteachsex.com/tube/watch/314082`)
- `Babes - 3075191 - Give In to Desire` (from `https://www.babes.com/scene/3075191/1`)

### JAV
Name the file after its JAV ID. The plugin recognises it on its own and searches JAVLibrary:
- `ABC-123.mp4`
- `JAV ABC-123.mp4`
- `JAVLibrary ABC-123.mp4` (forces JAVLibrary)

## Supported sites
See the [site list](./docs/sitelist.md). R18.com has shut down, so JAV matching goes through JAVLibrary.

## Troubleshooting
- **Plugin missing from the Catalog**: check the repository URL above, and that the server runs Jellyfin 12.0 or newer.
- **"Checksum didn't match" on install**: the release zip and `manifest.json` are out of step. Publish again with the Release workflow.
- **Nothing found for JAV files**: make sure FlareSolverr is running and reachable from Jellyfin.
- **Logs**: Dashboard → **Logs**, and search for `PhoenixAdult`.

## Development

### Build locally
Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Python 3.

```
python3 built.py
```

This builds the plugin, writes `dist/Jellyfin.Plugin.PhoenixAdult_<version>.zip` (the merged DLL and `meta.json` only) and adds that version with its MD5 checksum to `manifest.json`. Options: `--changelog "..."`, `--skip-build`, `--no-manifest`.

### Release
1. Bump `<AssemblyVersion>` in `Jellyfin.Plugin.PhoenixAdult/PhoenixAdult.csproj`.
2. Push to `main`. The **Build** workflow compiles it.
3. Actions → **Release** → *Run workflow*, and enter the changelog. This publishes the GitHub Release and commits the updated `manifest.json`, so Jellyfin servers see the new version.

### Databases
`data/SiteList.json`, `data/Actors.json` and `data/Genres.json` hold the site list, actor aliases and genre rules. They are bundled into the plugin and served to installed plugins through the *Update Database* task, so changes pushed to `main` reach users within a day without a new release.

## Credits
Based on [PhoenixAdult](https://github.com/DirtyRacer1337/Jellyfin.Plugin.PhoenixAdult) by DirtyRacer1337, itself a port of the PhoenixAdult Plex agent.
