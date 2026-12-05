# PhoenixAdult

A Jellyfin metadata provider for adult videos. It fills in titles, summaries, studios, release dates, genres, performers and artwork by pulling them from the original sites, including JAV through R18Dev, FANZA, JAVDatabase and JAVLibrary.

[![Current Release](https://img.shields.io/github/v/release/underdoux/Jellyfin_adult)](https://github.com/underdoux/Jellyfin_adult/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/underdoux/Jellyfin_adult/build.yml?branch=main)](https://github.com/underdoux/Jellyfin_adult/actions/workflows/build.yml)
[![License](https://img.shields.io/github/license/underdoux/Jellyfin_adult)](./LICENSE)

------------

## Requirements
- **Jellyfin 12.0 or newer.** Older servers (10.x) are not supported by this build.
- Optional: [FlareSolverr](https://github.com/FlareSolverr/FlareSolverr) for sites behind Cloudflare, such as JAVLibrary. Not needed for R18Dev, FANZA, JAVDatabase or DMMImages.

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
| FlareSolverr URL | Optional, empty by default. Address of your FlareSolverr instance, e.g. `http://localhost:8191/`, for Cloudflare-protected sites such as JAVLibrary. When it is empty or FlareSolverr does not answer, those sites are skipped instead of failing (checked again every 5 minutes, or at once when the URL changes). A new URL is used without a restart. |
| Proxy | SOCKS5 proxy for all requests, optionally with login. The same proxy is passed to FlareSolverr. |
| Use file path | Also look at folder names to find the site, e.g. `Blacked/2018-12-11 - The Real Thing.mp4`. |
| Default site name | Site to assume when the file name does not start with one. |
| MetadataAPI token | Token for [metadataapi.net](https://metadataapi.net), used as a fallback when no site matches. |
| FANZA (DMM) API ID / Affiliate ID | Optional. Enables the official FANZA source for JAV (Japanese titles, genres and names). Register at [affiliate.dmm.com/api](https://affiliate.dmm.com/api/); the affiliate ID must end in `-990` to `-999`. |
| Disable actors / genres | Skip performers or genres. |
| Disable image validation / size | Skip checking that images exist and reading their size (faster, less accurate). |
| Disable auto identify | Only use matches you pick yourself via *Identify*. |
| Actor name source, JAV naming style, genre sorting | How names and genres are cleaned up. |

### FlareSolverr (only for JAVLibrary)
JAV files are matched through R18Dev, FANZA and JAVDatabase first, and none of them needs FlareSolverr. Only JAVLibrary answers plain requests with a Cloudflare challenge. Run FlareSolverr next to Jellyfin, for example with Docker:

```
docker run -d --name flaresolverr -p 8191:8191 --restart unless-stopped ghcr.io/flaresolverr/flaresolverr:latest
```

Then set the FlareSolverr URL in the plugin settings (use the container name or host IP instead of `localhost` if Jellyfin runs in another container). Without it, JAVLibrary is skipped and the other sources still work.

## Scheduled tasks
Found under Dashboard → **Scheduled Tasks** → *PhoenixAdult*.

| Task | Default schedule | Purpose |
|---|---|---|
| Update Database | On startup and every 24 h | Downloads the latest site, actor and genre lists from this repository's `data/` folder. A bundled copy is used until the first download succeeds. |
| Cleanup Actors | Sundays 12:00 | Re-applies actor name cleanup to existing items. |
| Cleanup Genres | Sundays 12:00 | Re-applies genre cleanup to existing items. |
| Add Collection | Sundays 12:00 | Creates a collection per studio. |
| Cleanup Service Data | Every 24 h | Removes expired site tokens and old debug logs. |
| Self Test | Manual only | Checks the plugin can work. See [Check that it works](#check-that-it-works). |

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
Name the file after its JAV ID. The plugin recognises it on its own and tries these sources in order, stopping at the first exact match:

| Source | Language | Needs |
|---|---|---|
| R18Dev ([r18.dev](https://r18.dev)) | English | Nothing |
| FANZA (official DMM API) | Japanese | API ID and affiliate ID in the settings, skipped otherwise |
| JAVDatabase ([javdatabase.com](https://www.javdatabase.com)) | English | Nothing |
| JAVLibrary | English | FlareSolverr |
| DMMImages (DMM image server) | None: cover and screenshots only, title is the JAV ID | Nothing |

- `ABC-123.mp4` or `JAV ABC-123.mp4` (automatic)
- The code is also found inside longer names: `ABC-123-C.mp4`, `ABC-123-UC.mp4`, `ABC-123-cd1.mp4`, `ABC123.mp4`, `abc00123.mp4`, `ABC-123 1080p.mp4`, `site.com@ABC-123.mp4`
- `-C` / `-ch` at the end adds the tag **Subtitled**, `-UC` / `-U` the tag **Uncensored**
- `R18Dev ABC-123.mp4`, `FANZA ABC-123.mp4`, `JAVDatabase ABC-123.mp4`, `JAVLibrary ABC-123.mp4` or `DMMImages ABC-123.mp4` (force one source, e.g. FANZA for Japanese titles)

## Supported sites
See the [site list](./docs/sitelist.md). R18.com has shut down; its replacement here is R18Dev.

## Check that it works
Dashboard → **Plugins** → **PhoenixAdult** → **Run Self Test**, or Dashboard → **Scheduled Tasks** → *PhoenixAdult* → **Self Test**. It changes nothing in the library, and it checks:

1. **Database**: the site list is loaded and knows every JAV source.
2. **Libraries**: PhoenixAdult is ticked as a movie metadata downloader and image fetcher, and comes first. Jellyfin never calls the plugin for a library where it is not ticked, so nothing about it appears in the log.
3. **Sources**: it fetches `SSIS-001` with the automatic JAV search and with each source on its own: search, then metadata, then images.
4. **Your files**: in the libraries that use PhoenixAdult only, it tries to match the 5 newest movies the plugin has not matched yet, and logs what each would match.

The task ends as **Failed** when something stops the plugin from working: no database, not enabled in any movie library, or the JAV search finds nothing. One source failing on its own only gives a warning. The plugin settings page lists the results of the last run, without file names or folder paths because every signed-in user can read the plugin settings. The full results, file names included, are in Dashboard → **Logs** (admins only), on lines starting with `[SelfTest]`:

```
[SelfTest] OK Library "Movies" (/movies-f2): PhoenixAdult is a metadata downloader
[SelfTest] OK JAV (automatic): 42#0#52#0#... "...", 2 actors, 6 genres, 1 posters, 11 backdrops (1830 ms)
[SelfTest] OK "ZNN-001": would match 42#0#52#0#... "...", refresh its metadata to apply
```

## Troubleshooting
- **Plugin missing from the Catalog**: check the repository URL above, and that the server runs Jellyfin 12.0 or newer.
- **"Checksum didn't match" on install**: the release zip and `manifest.json` are out of step. Publish again with the Release workflow.
- **Nothing from PhoenixAdult in the log**: run the Self Test task. Most often the plugin is not ticked as a metadata downloader of the library.
- **Nothing found for JAV files**: check the file is named after the JAV ID (`ABC-123`). For titles only on JAVLibrary, make sure FlareSolverr is running and reachable from Jellyfin.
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
