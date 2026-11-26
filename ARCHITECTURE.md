# How it's built

A short map of the solution. For installation and usage, see [README.md](README.md).

## The flow

One build (on start-up, then every 12 hours):

```
Provider (Xtream API)          Free EPG sources (epgshare01, epg.pw, provider xmltv, iptv-org names)
        │                                   │
        ▼                                   ▼
 1. live channels ──► 2. filter ──► 3. group ──► 5. match ◄── 4. download + scan
                                                    │
                                                    ▼
                                    6. programmes ──► SQLite history (epg.db)
                                                    │
                                                    ▼
                    7. epg.xml.gz, playlist.m3u, reports, guide data ──► web server ──► TiviMate / browser
```

The web server runs all the time and serves the files from the last finished build.

## Terms

| Term | Meaning |
|---|---|
| **Stream** | One entry in the provider's channel list, e.g. `UK: SKY SPORTS ACTION ᴿᴬᵂ` |
| **Logical channel** | All quality variants of one channel together (HD, 4K, RAW…), with a key like `uk\|skysportsaction` |
| **Source channel** | A channel in a free EPG source, e.g. `Sky.Sports.Action.HD.uk` in epgshare01 |
| **Matching** | Linking a logical channel to the source channel that has its guide |
| **Fuzzy matching** | Matching names that are almost the same (`DISCOVERY CHANEL` ↔ `Discovery Channel`). A similarity score from 0 to 100 counts how many letters differ; 90 or more is accepted. Numbers must be equal, so Sky Sports 1 never matches Sky Sports 2. |
| **Override** | A manual link in `config/overrides.json` that beats automatic matching |
| **Gap filling** | Using a second source for times the main source has no programmes |

## Folders

| Folder | What |
|---|---|
| `src/EpgBuilder/` | The application (.NET 10) |
| `tests/EpgBuilder.Tests/` | Unit tests |
| `config/` | Your manual fixes; mounted read-only into the container at `/config` |
| `deploy/` | Compose file used on the server (runs the packed image) |
| `dist/` | Output of `pack.ps1`: what you copy to the server. Contains `.env`, not in git. |
| `data/` | Local test runs only (cache, database, output). Not in git. |

## Root files

| File | What it does |
|---|---|
| `Dockerfile` | Builds the image: compiles with the .NET SDK, runs on the slim ASP.NET image as a non-root user, port 8080 inside |
| `docker-compose.yml` | Builds the image from source and runs it (used when building on the server) |
| `deploy/docker-compose.yml` | Runs the pre-built image from `epg-builder.tar` (copied to `dist`) |
| `pack.ps1` | Builds the image, saves it as `epg-builder.tar` and fills `dist/epg-builder/` |
| `.env` | Your provider login and settings. Never in git or in the image. |
| `.env.example` | Template for `.env` |
| `config/overrides.json` | Manual channel links and unlinks |
| `.gitignore`, `.dockerignore` | Keep credentials, build output and data out of git and the image |
| `EpgBuilder.sln` | Visual Studio / `dotnet` solution |
| `README.md` | What it is, disclaimer, installation, usage, settings |
| `ARCHITECTURE.md` | This file |
| `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md` | How to contribute, rules of conduct, how to report security problems |
| `LICENSE` | MIT license |
| `.github/FUNDING.yml` | Ko-fi link: GitHub shows a *Sponsor* button on the repository |
| `.github/ISSUE_TEMPLATE/` | Templates for bug reports, feature requests and wrong/missing guides |
| `.github/pull_request_template.md` | Checklist for pull requests |

## Application (`src/EpgBuilder/`)

| File | What it does |
|---|---|
| `Program.cs` | Starts the web server, registers services, defines all URLs (`/`, `/guide`, `/epg.xml.gz`, `/play/…`), `--once` mode |
| `Worker.cs` | Background timer: runs a build on start-up and every `RefreshHours`, or when *Rebuild now* is pressed |
| `BuildPipeline.cs` | The build itself, step 1 to 7, and the build status shown on the status page |
| `Options.cs` | All settings as classes (section `Epg`) |
| `appsettings.json` | Default settings: filters, matching thresholds, sources, output |
| `StatusPage.cs` | HTML of the status page (`/`) |
| `GuidePage.cs` | HTML and JavaScript of the visual guide (`/guide`), including the video player (hls.js) |

**`Xtream/`**

| File | What it does |
|---|---|
| `XtreamClient.cs` | Calls the provider's API: live categories, live streams, server time zone; builds guide, stream, HLS and catch-up URLs |

**`Sources/`**

| File | What it does |
|---|---|
| `SourceDownloader.cs` | Finds and downloads the source files, with cache, retries and fallback to the cached copy |
| `XmltvScanner.cs` | Reads a source file twice: first the channels and statistics, then only the programmes that are needed |
| `SourceChannel.cs` | One channel in a source file: id, names, country, how many days of data |

**`Matching/`**

| File | What it does |
|---|---|
| `ChannelFilter.cs` | Decides which streams are left out (radio, PPV, events, separators) |
| `NameNormalizer.cs` | Turns names and ids into comparable keys (`UK: SKY SPORTS ACTION ᴿᴬᵂ` → `skysportsaction`) |
| `CountryResolver.cs` | Derives the country from a category name (`AR| SAUDI` → sa) |
| `LogicalChannel.cs` | One channel with all its quality variants, and its match result |
| `AliasDatabase.cs` | Alternative and former channel names from iptv-org |
| `Overrides.cs` | Reads `config/overrides.json` |
| `Matcher.cs` | Finds the best source channel per channel: override → provider id → exact name → alternative name → fuzzy (almost the same name) → same name in another country |

**`Storage/`**

| File | What it does |
|---|---|
| `ProgrammeStore.cs` | SQLite database with programme history: merges each build, fills gaps, removes old data |

**`Output/`**

| File | What it does |
|---|---|
| `OutputWriter.cs` | Writes `epg.xml.gz`, `playlist.m3u`, `channels.txt`, `unmatched.csv`, `review.csv`, `excluded.txt` |
| `OutputChannel.cs` | One `<channel>` in the guide: id, names, logo |
| `GuideIndex.cs` | Data for the guide page: channel list file (with each channel's playable streams) and programme lookups from the database |

**`Xmltv/`**

| File | What it does |
|---|---|
| `Xmltv.cs` | XMLTV helpers: open (gzipped) files, parse and format times |

## Tests (`tests/EpgBuilder.Tests/`)

| File | What it tests |
|---|---|
| `NormalizerTests.cs` | Name normalization, countries, fuzzy rules (no false matches like Sky Sports 1 ↔ F1), time parsing |
| `OutputTests.cs` | Leaving out programme details from the file |

## Data in the container (volume `epg-data`, at `/data`)

| Path | What |
|---|---|
| `/data/cache/<source>/` | Downloaded source files, with `.meta` files for conditional downloads |
| `/data/epg.db` | Programme history (SQLite) |
| `/data/output/` | `epg.xml.gz`, `playlist.m3u`, reports, `status.json`, `guide-channels.json` |
