# PhoenixAdult

This metadata provider helps fill Jellyfin/Emby with information for your adult videos by pulling from the original site

[![GPL 2.0 License](https://img.shields.io/github/license/DirtyRacer1337/Jellyfin.Plugin.PhoenixAdult)](./LICENSE)
[![Current Release](https://img.shields.io/github/release/DirtyRacer1337/Jellyfin.Plugin.PhoenixAdult)](https://github.com/DirtyRacer1337/Jellyfin.Plugin.PhoenixAdult/releases/latest)
[![Build status](https://img.shields.io/github/actions/workflow/status/DirtyRacer1337/Jellyfin.Plugin.PhoenixAdult/release.yml)](https://github.com/DirtyRacer1337/Jellyfin.Plugin.PhoenixAdult/releases/tag/nightly)

------------

## Install
Requires **Jellyfin 12.0 or newer**.

- Repository:
  - Dashboard → Plugins → Repositories → add `https://raw.githubusercontent.com/underdoux/Jellyfin_adult/main/manifest.json`
  - Install **PhoenixAdult** from the Catalog and restart Jellyfin.
- Manual:
  - Download the zip from the [Latest Release](https://github.com/underdoux/Jellyfin_adult/releases/latest)
  - Extract it into `<jellyfin data>/plugins/PhoenixAdult/` and restart Jellyfin.
- Sites behind Cloudflare (e.g. JAVLibrary) need [FlareSolverr](https://github.com/FlareSolverr/FlareSolverr); set its URL in the plugin settings (default `http://localhost:8191/`).

## Build & Release
- Local: install the .NET 10 SDK and run `python3 built.py`. It builds the plugin, writes `dist/Jellyfin.Plugin.PhoenixAdult_<version>.zip` (merged DLL + `meta.json` only) and adds the version, with its MD5 checksum, to `manifest.json`.
- CI: every push to `main` is built by `.github/workflows/build.yml`.
- Release: bump `<AssemblyVersion>` in `Jellyfin.Plugin.PhoenixAdult/PhoenixAdult.csproj`, then run the **Release** workflow from the Actions tab. It publishes the GitHub Release and commits the updated `manifest.json`.
- Site/actor/genre databases live in `data/`. The plugin ships a copy and the "Update Database" scheduled task refreshes it from this repository.

## Features
- Scrapes any available Metadata, including:
  - Scene Title
  - Scene Summary
  - Studio
  - Release Date
  - Genres / Categories / Tags
  - PornStars
  - Movie Poster(s) / Background Art

## File Naming

### Here are some naming structures we recommend:
- `SiteName` - `YYYY-MM-DD` - `Scene Name` `.[ext]`
- `SiteName` - `Scene Name` `.[ext]`
- `SiteName` - `YYYY-MM-DD` - `Actor(s)` `.[ext]`
- `SiteName` - `Actor(s)` `.[ext]`

Real world examples:
- `Blacked - 2018-12-11 - The Real Thing.mp4`
- `Blacked - Hot Vacation Adventures.mp4`
- `Blacked - 2018-09-07 - Alecia Fox.mp4`
- `Blacked - Alecia Fox Joss Lescaf.mp4`

Some sites do not have a search function available. This is where SceneID and Direct URL come in to play.
See the [manual searching document](./docs/manualsearch.md) for more information.

#### If you would prefer to integrate SceneID's into your filenames, instead of manually matching in Jellyfin, here are some naming structures we recommend:
- `SiteName` - `YYYY-MM-DD` - `SceneID` `.[ext]`
- `SiteName` - `SceneID` `.[ext]`
- `SiteName` - `SceneID` - `Scene Name` `.[ext]`

Real world examples:
- `EvilAngel - 2016-10-02 - 119883` (taken from the URL [https://www.evilangel.com/en/video/Allie--Lilys-Slobbery-Anal-Threesome/**119883**](https://www.evilangel.com/en/video/Allie--Lilys-Slobbery-Anal-Threesome/119883))
- `MomsTeachSex - 314082` (taken from the URL [https://momsteachsex.com/tube/watch/**314082**](https://momsteachsex.com/tube/watch/314082))
- `Babes - 3075191 - Give In to Desire` (taken from the URL [https://www.babes.com/scene/**3075191**/1](https://www.babes.com/scene/3075191/1))

## Supported Networks
To view the full list of supported sites, [check out the sitelist doc](./docs/sitelist.md).
