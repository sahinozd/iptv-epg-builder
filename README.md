# EPG Builder

[![Ko-fi](https://img.shields.io/badge/Support%20me%20on-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white)](https://ko-fi.com/sahinozd)

A self-hosted Docker service that builds a complete TV guide (EPG) for the live TV channels of an IPTV
subscription, from free public EPG sources, and serves it to TiviMate over your home network.

It reads the live channel list from the provider's Xtream Codes API, matches every channel to the best available
guide data, keeps a history of past programmes, and publishes one `epg.xml.gz` file. It rebuilds that file twice
a day. A status page and a visual TV-guide page show what's in it and what couldn't be matched.

> [!IMPORTANT]
> **This is only an EPG (TV guide) tool.** It does not provide, host, sell or share any TV channels, streams,
> playlists or subscriptions, and it has no affiliation with any IPTV provider, including Strong 8K. It only
> combines free, publicly available guide data with the channel list of a subscription you already have.
> The author does not support or endorse illegal IPTV services. You are responsible for making sure the
> services you use are legal where you live.

## Contents

- [Why this exists](#why-this-exists)
- [What it does](#what-it-does)
- [Requirements](#requirements)
- [Installation](#installation)
- [Using it in TiviMate](#using-it-in-tivimate)
- [The web pages and files](#the-web-pages-and-files)
- [How it works](#how-it-works)
- [Fixing a channel by hand](#fixing-a-channel-by-hand)
- [Settings](#settings)
- [Size of epg.xml.gz](#size-of-epgxmlgz)
- [Network and security](#network-and-security)
- [Troubleshooting](#troubleshooting)
- [Other IPTV providers](#other-iptv-providers)
- [Development](#development)
- [Disclaimer](#disclaimer)
- [Contributing](#contributing)
- [License](#license)
- [Support](#-support)

## Why this exists

This was built and tested with a **Strong 8K IPTV** subscription, watched in **TiviMate**, and works with other
providers that offer an Xtream Codes login.

The subscription has a huge channel list, over 57,000 live streams in about 1,000 categories, from dozens of
countries and in several quality variants each (HD, FHD, 4K, RAW…). The guide that comes with it is poor:

- many channels have **no guide at all**, or a guide that belongs to a different channel;
- the provider's own guide covers only a small part of the channels and only about 3 days ahead;
- there is **no history**, so catch-up channels show nothing to play back.

Free EPG sources (epgshare01, epg.pw) do have good guide data for thousands of these channels, but under
different names and ids (`UK: SKY SPORTS ACTION ᵁᴸᵀᴿᴬ ᴿᴬᵂ` at the provider is `Sky.Sports.Action.HD.uk` at epgshare01). Linking
them by hand is impossible at this scale. This service does that linking automatically, combines the sources,
builds up history, and gives TiviMate one guide that works for as many channels as possible.

Measured on the Strong 8K line-up: about **10,500 channels (40%) get a guide**, covering about **19,000 streams**.
Most of the remaining channels are things no guide exists for: series loops ("PEAKY BLINDERS S06"), 24/7 channels,
"NETFLIX SERIES 3"-style slots and small local stations. Every one of them is listed in `unmatched.csv`.

## What it does

- **Live TV only.** Reads only the live categories and live streams from the provider: no movies, series or other
  data. Radio, PPV, event slots, replay categories and separator lines (`#####`) are left out.
- **Free, global sources.** Combines epgshare01 (about 100 country files, updated several times a day), epg.pw,
  the provider's own guide and the iptv-org channel database (alternative and former channel names).
- **Automatic matching.** Links every channel to the best source, with a clear order of methods from exact to
  fuzzy, and checks that prevent typical mistakes (Sky Sports 1 ≠ Sky Sports F1, Sky Cinema ≠ Sky Cinema +1).
- **Gap filling.** When a channel exists in several sources, the one with the most upcoming data is used and up
  to two others fill holes.
- **History.** Keeps past programmes in a database, so after a week the guide reaches 7 days back, which is useful
  for catch-up.
- **Reports.** Lists unmatched channels (with the closest candidate), uncertain matches to review, and everything
  that was excluded.
- **Manual fixes.** `config/overrides.json` lets you link or unlink any channel by hand.
- **Works with both TiviMate setups:** the Xtream login you already have, or an M3U playlist this service
  generates with exact channel ids.
- **Web pages:** a status page with statistics and a *Rebuild now* button, and a visual TV guide to browse the
  contents of the file.
- **Runs unattended:** rebuilds every 12 hours, keeps serving the previous file while it builds, and survives
  source or provider outages by falling back to cached copies.

## Requirements

- A Linux server with Docker and Docker Compose on your home network (built and used on a Debian mini PC with an
  Intel N100). A few GB of free disk for the source cache and the history database; a build runs a few minutes
  at full load, twice a day.
- An Xtream Codes IPTV subscription (URL, username, password).
- To build the image: a Windows PC with Docker Desktop (which needs WSL: `wsl --install` in an admin PowerShell,
  then restart). Or build directly on the server, see [Build on the server instead](#build-on-the-server-instead).

In this README, **`<docker-host-ip>`** is the IP address of the server that runs the container, for example
`192.168.1.20`. Run `hostname -I` on the server to see it.

## Installation

The image is built on the Windows PC and copied to the server as a single file, so the server needs no source
code. The service listens on port **8095** (8080 is often already in use; change it with `EPG_PORT`).

### 1. Configure

Copy `.env.example` to `.env` and fill in the provider details:

```
XTREAM_URL=http://your-provider.example
XTREAM_USERNAME=...
XTREAM_PASSWORD=...
```

Use `http://`: Strong 8K refuses `https`. All other settings have good defaults, see [Settings](#settings).
`.env` is ignored by git and is not included in the image.

### 2. Pack (on the Windows PC)

```powershell
cd "C:\Repo\Docker iptv epg"
.\pack.ps1            # Intel/AMD server (amd64)
.\pack.ps1 -Arm64     # ARM server, e.g. Raspberry Pi
```

Not sure which? Run `dpkg --print-architecture` on the server.

`pack.ps1` builds the image and fills `dist\epg-builder\` with everything the server needs:

```
epg-builder/
├── epg-builder.tar        the image (~120 MB)
├── docker-compose.yml     uses that image (from deploy/docker-compose.yml)
├── .env                   your settings and provider login (hidden file: ls -la shows it)
└── config/overrides.json  manual match fixes (a later pack never overwrites your edits)
```

`dist\` contains your credentials and is ignored by git. Delete any extra copies you make (USB sticks etc.).

### 3. Copy to the server

From PowerShell on Windows. Use the IP address: a host name may resolve to an address Windows can't reach.

```powershell
scp -r "C:\Repo\Docker iptv epg\dist\epg-builder" <user>@<docker-host-ip>:~/
```

scp asks for the password itself. If you want the folder somewhere your user can't write to (for example
`/opt` or a USB drive), copy it to your home folder first and move it as root:

```sh
mv /home/<user>/epg-builder /opt/
```

On a USB drive formatted as exFAT/NTFS, `mv` prints `failed to preserve ownership … Operation not permitted`
for every file. That's harmless: the drive can't store Linux file owners; the files are moved.

### 4. Start (on the server)

```sh
cd /opt/epg-builder
docker load -i epg-builder.tar
docker compose up -d
docker compose logs -f        # Ctrl+C stops watching; the container keeps running
```

Not root? Put `sudo` before the docker commands. `docker compose` not found? Use `docker-compose`.

The first build takes 2–6 minutes depending on the CPU. The log shows the steps:

1. `37,272 streams included, 20,089 excluded`: channel list fetched from the provider
2. `… downloaded … bytes`: one line per EPG source file
3. `Scanned …`: one line per file
4. `Matched … of … logical channels`
5. `Read … programmes`, then `Merged … programmes`
6. `Wrote epg.xml.gz: …`: the slowest step, the XML is compressed while it's written
7. `Build finished in …s, success=True`

Then open `http://<docker-host-ip>:8095/`.

### Updating to a new version

Run `.\pack.ps1` again, copy the new `epg-builder.tar` (and `docker-compose.yml` / `.env` if they changed) to the
server, and run in the folder there:

```sh
docker load -i epg-builder.tar
docker compose up -d
```

The history database lives in the Docker volume `epg-data`, not in the folder, so it survives updates, restarts
and moving the folder.

The status page shows the version next to the title, e.g. `v1.1.0 · 9d1a86a` (the `<Version>` in
`src/EpgBuilder/EpgBuilder.csproj` and the git commit it was built from; `(modified)` means built with
uncommitted changes). Raise `<Version>` for a release; `pack.ps1` also tags the image as `epg-builder:<version>`.

### Build on the server instead

Copy the whole project folder (without `bin`, `obj`, `data` and `dist`) to the server, create `.env` there and
run `docker compose up -d --build`. The root `docker-compose.yml` builds the image from source. No Windows PC
or WSL needed, but you need the source on the server for every update.

## Using it in TiviMate

Start with option A. If channels that have a guide on the `/guide` page stay empty in TiviMate, switch to B.

**A. Keep the Xtream login (no change to your playlist)**

1. Settings → Playlists → your playlist: turn off the provider's EPG.
2. Settings → EPG → Add EPG source: `http://<docker-host-ip>:8095/epg.xml.gz`
3. Update EPG. The first load takes a minute or two.

How the link works: streams that have an EPG id from the provider keep that same id in this guide, so TiviMate
links them automatically. Streams without one are matched by TiviMate on channel name: every provider stream name
is listed as a `display-name` in the guide.

**B. Use the M3U playlist from this service (most reliable)**

Settings → Playlists → Add playlist → Enter URL: `http://<docker-host-ip>:8095/playlist.m3u`

The guide URL is built into the playlist (`url-tvg`), and every channel carries the exact `tvg-id` of the guide,
so every matched channel links. Catch-up is set (`catchup="xc"` plus the number of days) for channels that
support it. The playlist contains your provider login in the stream URLs: see [Network and security](#network-and-security).

## The web pages and files

| URL | What |
|---|---|
| `/` | Status page |
| `/guide` | Visual TV guide of the contents of `epg.xml.gz` |
| `/epg.xml.gz` | The guide for TiviMate (XMLTV, gzip) |
| `/playlist.m3u` | M3U playlist with matching `tvg-id`s (contains your login) |
| `/channels.txt` | Every included stream with its guide status |
| `/unmatched.csv` | Channels without a guide, with the closest candidate |
| `/review.csv` | Less certain matches, worth checking |
| `/excluded.txt` | Everything that was left out, with the reason |
| `/status.json` | Result of the last build, machine readable |
| `/play/<stream id>.m3u8` | Used by the player on the guide page: redirects to the provider's stream (contains your login) |
| `POST /rebuild` | Start a build now (the *Rebuild now* button) |

### Status page (`/`)

The overview of the service:

- **Status line:** *last build OK* / *last build failed* / *building…*, when the last build finished, how long it
  took, and when the next one runs.
- **Links** to the guide, the playlist and all reports, with the full URL to copy into TiviMate.
- **Statistics:** live streams at the provider, included streams, channels (quality variants merged), channels and
  streams with a guide (and the percentage), number of programmes, size of `epg.xml.gz`, number of source files.
- **Match method:** how many channels were matched by each method (`name`, `provider-id`, `alias`, `fuzzy`…).
- **Main source:** how many channels get their guide mainly from each source.
- **Messages:** errors (for example a source that couldn't be downloaded) and warnings (for example an override
  that points to a channel that doesn't exist).
- **Rebuild now:** starts a build immediately, for example after editing `overrides.json`.

While a build runs, the numbers are those of the running build: programmes and file size show 0 until the file is
written. The page doesn't refresh by itself. The previous `epg.xml.gz` is served until the new one is complete.

### Guide page (`/guide`)

A TV-guide grid of everything in `epg.xml.gz`, like the guide in TiviMate:

- **One row per channel** with logo, name, country and source; **programmes on a timeline**, 30-minute scale.
- **Day buttons** from the oldest history to the last day ahead; *Now* jumps to the current time.
- A **red line** marks the current time, programmes on air now are highlighted, past ones are dimmed.
- A **↺ icon** before the title marks programmes you can play from the start (catch-up): on now or already aired,
  within the channel's catch-up days.
- **Search** by channel name, **filter** by country or by source, and **catch-up only**.
- **Click a programme** for its details: title, episode title, time and duration, categories, description,
  season/episode, programme image and which source it came from.
- **Click a channel** for how it was matched: XMLTV id, key (for `overrides.json`), match method and score, source
  channel, gap-filling sources, catch-up, history start, and all stream names that use it.
- The header shows the **size of `epg.xml.gz`**, the number of programmes and when it was built.
- **Watch** right in the browser, see below.

The file itself (~650 MB unpacked) is far too big for a browser. The page loads only the visible channels for the
selected day, from the same database the file is written from. It's fast with 10,000+ channels and works on a
phone.

#### Watching from the guide

Click a programme, then the play button on its image or one of the buttons under the title:

| Programme | Buttons |
|---|---|
| On now | **Watch live**, and **Play from the start** on channels with catch-up. When *from the start* reaches the current time, it switches to live by itself. |
| Already aired | **Play**, on channels with catch-up, within the provider's catch-up days |
| Still to come | **Watch channel live** |

Clicking a channel also gives **Watch live**. The video opens in a window on top of the guide, with full screen,
a *Go live* / *From the start* switch, and a list of the channel's streams (HD, 4K, RAW…) when there is more than
one. The stream you pick is remembered per channel. *Esc* or ✕ closes the player.

How it works: the browser plays the provider's HLS stream (`.m3u8`) directly, with
[hls.js](https://github.com/video-dev/hls.js) (loaded from the jsDelivr CDN); Safari and iOS play HLS natively.
Nothing is converted on the server. Things to know:

- **Connections.** Watching uses one of your subscription's connections. With a 1-connection plan, TiviMate stops
  while the browser plays, and the other way round. Closing the player frees the connection.
- **Your login.** `/play/…` redirects to the provider's stream URL, which contains your username and password, like
  the playlist. LAN only (see [Network and security](#network-and-security)).
- **Offline streams.** Some streams are offline at the provider (it sends a black placeholder video). The player
  detects that, and streams that don't play, and moves to the channel's next stream by itself.
- **Formats.** Most streams are H.264 video with AAC or MP2 sound, which every browser plays. H.265 (HEVC) video
  plays in Edge and Safari, and in Chrome only with a suitable graphics card; those streams are put last in the
  stream list. AC3 / E-AC3 sound plays in Edge and Safari, not in Chrome or Firefox. A few old streams use MPEG-2
  video, which no browser shows: the player then tries another stream, or plays the sound only.
- **Catch-up times** are sent in the provider's time zone (read from the provider's API).

### Reports

**`channels.txt`**: one line per included stream, tab separated:

| Column | Meaning |
|---|---|
| `stream_id`, `name`, `category` | The stream at the provider |
| `country` | Country derived from the category |
| `tvg_id` | Channel id in `epg.xml.gz` / `playlist.m3u` |
| `status` | `ok` (has a guide), `no-epg`, or `disabled` (set to `none` in overrides) |
| `method`, `score` | How it was matched and how sure (100 = exact id) |
| `source`, `source_channel`, `source_name` | Where the guide comes from |
| `days_ahead` | Days of programmes ahead in that source |
| `key` | Channel key, used in `overrides.json` |

**`unmatched.csv`**: one line per channel without a guide: `key`, `country`, `name`, number of `streams`, an
`example_stream`, `categories`, and the `closest_candidate` that was found but rejected, with its name and score.
That candidate is often what you need for an override.

**`review.csv`**: matches that are probably right but less certain: fuzzy matches below score 96, matches via an
alternative name (`alias`), and matches to the same name in another country (`name-other-country`). Columns: `key`,
`name`, `example_stream`, `method`, `matched_to`, `matched_name`, `score`.

**`excluded.txt`**: every stream that was left out: `stream_id`, `name`, `category` and the `reason` (radio, PPV,
event slot, separator…).

**`status.json`**: the numbers from the status page, plus errors and warnings. Useful for monitoring, for example
a Home Assistant REST sensor that warns when `Success` is `false`.

## How it works

Every build (on start-up and then every 12 hours) runs these steps:

### 1. Read the provider's channels

Only `get_live_categories` and `get_live_streams` from the Xtream API. Streams are then filtered:

- **categories** with PPV, EVENTS, REPLAY or RADIO in the name;
- **stream names** that are separators (`#####`), event slots (`NO EVENT`, `LIVE EVENT`, `NEXT |`, PPV), or
  carry a date stamp like `(2026-11-25 20:00)`;
- **radio** by name, unless the name also says TV/TÉLÉ.

The patterns are in `appsettings.json` under `Epg:Filter`.

### 2. Group into channels

Stream names are normalized: country prefix, quality tags and Unicode decorations are removed
(`UK: SKY SPORTS ACTION ᵁᴸᵀᴿᴬ ᴿᴬᵂ` → `sky sports action`), and `&`, `+` and number words are unified.

The **country** comes from the category: `NL|` → nl, `AR| SAUDI` → Saudi Arabia, `MA| MALTA` → Malta,
`LA| COLOMBIA` → Colombia… For categories without a country (4K, 8K, mixed), the country suffix of the provider's
EPG id is used when there is one.

Streams with the same normalized name and country are one **logical channel**: `UK: SKY SPORTS ACTION HD`,
`UK: SKY SPORTS ACTION ᴿᴬᵂ` and `UK: SKY SPORTS ACTION 4K` all become `uk|skysportsaction`. That's the **key** you see in the
reports and use in overrides. 37,000 streams become about 26,000 channels.

### 3. Download the sources

| Source | What | Priority |
|---|---|---|
| [epgshare01](https://epgshare01.online/epgshare01/) | ~100 files per country/network, updated several times a day. Main source. | 100 |
| [epg.pw](https://epg.pw/xmltv.html) | ~20 country files, sometimes more days ahead | 70 |
| Provider (`xmltv.php`) | The provider's own guide, ~3 days, uses the provider's ids | 60 |
| [iptv-org database](https://github.com/iptv-org/database) | Alternative and former channel names, used for matching only | – |

Downloads use conditional requests (ETag / Last-Modified), so unchanged files aren't downloaded again. Each
download is retried 3 times; when a source fails, the cached copy from the previous build is used.

### 4. Match

Every channel is matched by the first method that finds something:

| Order | Method | What | Score |
|---|---|---|---|
| 1 | `override` | Your entry in `overrides.json` | – |
| 2 | `provider-id` | The provider's EPG id exists in a source | 100 |
| 3 | `name` | Same normalized name in the same country. Also US/Canadian call signs: `(KSTW)` → `KSTWDT` | 95 |
| 4 | `alias` | An alternative or former name from iptv-org (Fox Sports Southwest → FanDuel Sports Southwest) | 93 |
| 5 | `fuzzy` | Almost the same name in the same country (typo, cut-off word), see below | 90–99 |
| 6 | `name-other-country` | Exactly the same name in another country | 90 |

#### What "fuzzy" means

Fuzzy matching means **matching names that are almost, but not exactly, the same**. Provider names often have
typos, abbreviations or cut-off words, so an exact comparison misses them:

| Provider | Source | Difference |
|---|---|---|
| `DISCOVERY CHANEL` | `Discovery Channel` | typo |
| `DE: E! ENTERTAINM HEVC` | `E! Entertainment` | word cut off |
| `AR: Masr Quran Kareem` | `Misr Quran Kareem` | different spelling |
| `BH: RTV VOGOSCA` | `TV Vogošća HD` | extra word, accents |

For each candidate the service calculates a **similarity score from 0 to 100**: 100 means identical, and the
score drops with every letter that has to be added, removed or changed to turn one name into the other. Word order
doesn't matter, and filler words like "TV" and "Channel" are also compared without. Only candidates from the
same country are considered, and the highest score wins if it's high enough.

Similar spelling isn't always the same channel, so fuzzy matching refuses typical false matches:

- **numbers must be equal:** Sky Sports 1 ≠ Sky Sports 2 ≠ Sky Sports F1, Sky Cinema ≠ Sky Cinema +1;
- **short words must not change:** GEM ≠ GET;
- **an extra word isn't a truncation:** Canal+ CAN ≠ Canal+ UHD;
- numbers are only English words: Dutch "Een" is not "1".

A fuzzy match needs a score of at least 90, or 94 when the channel's country is unknown. Fuzzy matches below 96
are listed in `review.csv`, because they're the most likely to be wrong. Source channels that are PPV/event
slots or radio are never used.

When several source channels fit, the one with the most programmes ahead wins (then the best score, then the
source priority). Up to **two other sources fill gaps** where the main source has no programmes.

### 5. Store and keep history

Programmes go into a SQLite database (`/data/epg.db` in the volume), per channel key:

- each build replaces the programmes from the main source, from the earliest time that source delivers;
- gap-filling sources only add programmes where nothing overlaps;
- **the past is kept**, so history grows by a day per day of running, up to `PAST_DAYS`;
- older programmes, and channels that no longer exist at the provider, are removed.

### 6. Write the files

`epg.xml.gz` gets one `<channel>` per id, with all provider stream names as `display-name` and a logo, then the
programmes:

- **Channel ids:** a stream that has an EPG id from the provider keeps that id, so the Xtream login in TiviMate
  links it. Other channels get a readable id like `SkySportsAction.uk`.
- **History:** channels with catch-up get `PAST_DAYS` of history, others `PAST_DAYS_WITHOUT_CATCHUP`.
- **Times:** written in UTC; TiviMate converts to your time zone.
- **Contents:** details TiviMate doesn't show are left out (see [Size](#size-of-epgxmlgz)).
- **Safe replacement:** the file is written to a temporary file and swapped in when complete, so TiviMate never
  downloads a half-written guide.

Then `playlist.m3u`, the reports and the data for the guide page are written.

## Fixing a channel by hand

1. Find the channel's **key**: click the channel on the `/guide` page, or look in `channels.txt` / `unmatched.csv`
   (for example `nl|lellobee`).
2. Find the right **source channel**: the `closest_candidate` column in `unmatched.csv`, or look it up in a
   source file.
3. Edit `config/overrides.json` in the folder on the server:

```jsonc
{
  "Channels": {
    "nl|lellobee": "epgshare01:Lellobee.nl",   // link to this source channel
    "uk|crimeinvestigation": "none"            // wrong match: no guide for this channel
  },
  "Streams": {
    "123456": "Sky.Sports.Action.HD.uk"        // by provider stream_id (applies to its whole channel)
  }
}
```

The target is `source:channelId`, just `channelId` (searched in all sources), or `none`. Comments are allowed,
and keys starting with `_` are ignored. Overrides always win over automatic matching. Changes apply on the next
build: press *Rebuild now* on the status page. An override that points to a channel that doesn't exist shows up
as a warning on the status page.

## Settings

The common settings are in `.env`. To change one on the server:

```sh
cd /opt/epg-builder
nano .env
docker compose up -d     # restarts with the new settings and builds right away
```

Editing `.env` alone does nothing until `docker compose up -d` runs.

| Setting | Default | What it does |
|---|---|---|
| `XTREAM_URL` | | Provider URL. Strong 8K only works over `http://`. |
| `XTREAM_USERNAME`, `XTREAM_PASSWORD` | | Provider login |
| `EPG_PORT` | `8095` | Port on the server |
| `REFRESH_HOURS` | `12` | Hours between builds (twice a day). The sources don't update faster than every few hours. |
| `PAST_DAYS` | `7` | Days of history for channels with catch-up. Also how long the database keeps history. |
| `PAST_DAYS_WITHOUT_CATCHUP` | `7` | Days of history in the file for all other channels |
| `FUTURE_DAYS` | `7` | Days ahead (limited by the sources, usually 2–7) |
| `INCLUDE_COUNTRIES` | empty = all | Only these countries get a guide in the file, e.g. `nl,be,uk,de` |
| `PROGRAMME_ICONS` | `true` | Programme images. `false` leaves them out. |
| `TZ` | `Europe/Amsterdam` | Time zone for the logs |

### Advanced settings

Everything in `src/EpgBuilder/appsettings.json` can be changed without rebuilding the image: put the same
structure under `"Epg"` in `config/settings.json`, or use environment variables (`Epg__Matching__FuzzyAccept=92`).
The most useful ones:

| Setting | Default | What it does |
|---|---|---|
| `Filter:ExcludeCategoryPatterns` | PPV, EVENTS, REPLAY, RADIO | Regexes on category names that exclude a stream |
| `Filter:ExcludeNamePatterns` | separators, event slots, date stamps | Regexes on stream names that exclude a stream |
| `Filter:ExcludeRadio` | `true` | Exclude radio streams |
| `Filter:Exclude247` | `false` | Exclude 24/7 loop channels (they rarely have a guide) |
| `Matching:FuzzyAccept` | `90` | Minimum fuzzy score when the country is known |
| `Matching:FuzzyAcceptUnknownCountry` | `94` | Minimum fuzzy score when it isn't |
| `Matching:FuzzyReview` | `96` | Fuzzy matches below this go into `review.csv` |
| `Matching:MaxFillSources` | `2` | Extra sources that fill gaps |
| `Output:StripElements` | see below | Programme details left out of the file |
| `Sources` | epgshare01, epg.pw, provider | EPG sources: add, remove or change priorities |
| `Xtream:StreamExtension` | `ts` | Stream format in `playlist.m3u` (`ts` or `m3u8`) |
| `DownloadParallelism` | `3` | Simultaneous downloads |

## Size of epg.xml.gz

All ~11,000 matched channels with 1 day of history give about **80 MB** gzipped (~650 MB of XML). TiviMate on a
streaming stick can get slow with large files. What takes the space, measured on a real build:

| Part of the file | Share | Setting |
|---|---|---|
| Channels from countries you don't watch | US alone 22%, then PL, CA, PT, FR, DE… | `INCLUDE_COUNTRIES` |
| History | 34% with ~1 day of history; ~2.5× the file at 7 days | `PAST_DAYS_WITHOUT_CATCHUP` |
| Programme images | 12% | `PROGRAMME_ICONS` |
| Details TiviMate doesn't show | 8% | always left out |

These settings only change what goes into the file. The database keeps everything, so you can change your mind at
any time.

### Countries

```
INCLUDE_COUNTRIES=nl,be,uk,de
```

- Empty means all countries. Add or remove countries whenever you like (e.g. add `,tr`).
- A country you add back has its full history again right away: the database never dropped it.
- Channels without a known country (the "4K:" / "8K:" categories) are always included.
- Use the codes from the country filter on the `/guide` page; it lists exactly the codes the service uses.
- Channels of countries you leave out keep working in TiviMate, they just have no guide.

### Days of history

```
PAST_DAYS=7                    # catch-up channels, and how long the database keeps history
PAST_DAYS_WITHOUT_CATCHUP=1    # all other channels
FUTURE_DAYS=7
```

- History is only useful on channels with catch-up: only there can you play something that already aired. So
  `PAST_DAYS=7` with `PAST_DAYS_WITHOUT_CATCHUP=1` saves the most space for the least loss.
- Lowering a value makes the file smaller at the next build.
- Raising it takes time: the free sources only offer about 1 day back, so extra history builds up one day per day
  of running.
- Lowering `PAST_DAYS` permanently deletes older history from the database. Lowering
  `PAST_DAYS_WITHOUT_CATCHUP` only leaves it out of the file.

### Programme images

`PROGRAMME_ICONS=true` (default) keeps the programme images that TiviMate shows in the programme details.
`false` saves about 12%.

### Details TiviMate doesn't show

Besides title and description, the sources include extra fields per programme that TiviMate never displays.
They are always left out (about 8% smaller, no visible difference in TiviMate):

| Left out | What it is |
|---|---|
| `credits` | Cast, director, presenter |
| `audio`, `video` | e.g. "stereo", "HD", "16:9" |
| `country` | Country where the programme was made |
| `length` | Duration (TiviMate uses the start and end time) |
| `star-rating`, `review` | Review scores |
| `language`, `orig-language`, `subtitles`, `keyword`, `url` | Language, subtitles, keywords, website |

**Kept:** title, episode title, description, category, season/episode number, programme image, year, age rating
and the new/premiere/repeat markers. The list is `Output:StripElements`. The `/guide` page shows the full details,
because it reads from the database, not from the file.

## Network and security

The service is meant for your **home network only**. It has no login: anyone who can reach the port can open
every page, `/playlist.m3u` contains your provider username and password in the stream URLs, and the guide's
player can watch your channels.

Keep it internal:

| Check | Should be |
|---|---|
| Router port forwarding | No rule for port 8095 |
| Reverse proxy (Caddy, nginx…) | No route to port 8095 |
| Tailscale | No Funnel for 8095. Reaching it from your own devices over Tailscale is fine. |

Optional: Docker publishes the port on every network interface of the server, past the server's firewall. To
publish it on the home network address only, change the port line in `docker-compose.yml` to
`"<docker-host-ip>:${EPG_PORT:-8095}:8080"`. Only do this when the server has a fixed IP (a DHCP reservation in
the router); otherwise the container won't start after the IP changes.

Credentials:

- They live only in `.env`, never in the image or in git. Run `chmod 600 .env` on the server.
- `docker inspect` shows them to anyone with Docker access on the server (which equals root access).
- Delete stray copies of `.env` and `dist\`. If the login was ever shared somewhere, ask the provider for a new
  password and update `.env`.

The container runs as a non-root user.

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| `scp`: `Connection timed out` | Use the server's IP address instead of its host name. |
| `scp`: `stat remote: No such file or directory` | Your user can't reach the target folder. Copy to `~/` and move it as root. |
| `mv` / `cp`: `failed to preserve ownership` | Harmless on exFAT/NTFS drives. The files are copied. |
| Docker Desktop: *WSL is not installed* | `wsl --install` in an admin PowerShell, then restart Windows. |
| Status page: `provider/xmltv: download failed (… 502 (Bad Gateway))` | The provider's server had a hiccup. The build continues with the free sources (about 1,000 fewer channels with a guide). The next build retries; or press *Rebuild now* after 15–30 minutes. After one successful download, a cached copy is used when it fails again. |
| Status page stays at *building…* | The page doesn't refresh by itself. Check `docker compose logs --tail 15`. No new lines for 15+ minutes, or `fail:` lines? Something is wrong. |
| Status page shows 0 programmes / 0.0 MB | A build is running; the numbers appear when the file is written. |
| *Not built yet, try again in a few minutes* | The first build hasn't finished. |
| Warning about `overrides.json` | The file has an error, or points to a channel that doesn't exist. The guide still builds without that override. |
| A channel has a guide on `/guide` but not in TiviMate | With the Xtream login, TiviMate matches it by name and missed it. Use the M3U playlist, or check TiviMate's EPG source settings. |
| A channel has the wrong guide | Click it on `/guide` to see what it's matched to, then fix it in `overrides.json`. |
| TiviMate is slow or fails to load the guide | Make the file smaller: see [Size](#size-of-epgxmlgz). |
| Programmes are shifted by an hour | The source has wrong times for that channel. Link the channel to another source with an override. |

## Other IPTV providers

The service works with **any provider that has an Xtream Codes login**: put the provider's URL, username and
password in `.env`. It's tuned to the Strong 8K line-up, so with another provider check after the first build:

| Check | Good sign | Needs tuning |
|---|---|---|
| "channels with EPG" on the status page | 35–40% | Much lower: the country detection probably doesn't recognise their category names (`Matching/CountryResolver.cs`) |
| `excluded.txt` | Only radio, PPV, events | Normal TV channels: the filters don't fit their naming (`Epg:Filter`) |
| `unmatched.csv` | Mostly 24/7 and series loops | Big, well-known channels: the name normalization needs tuning |

Providers that offer only an M3U link (no Xtream login) aren't supported. For two providers at the same time, run
a second copy of the folder with its own `.env`, `EPG_PORT`, `container_name` and volume name, and add both guide
URLs in TiviMate.

## Development

Built with .NET 10 (ASP.NET Core minimal API, a background worker, SQLite). For a short description of every file
and folder, see [ARCHITECTURE.md](ARCHITECTURE.md).

```
EpgBuilder.sln
├── src/EpgBuilder/
│   ├── Program.cs              web host, endpoints, --once mode
│   ├── Worker.cs               runs a build on start-up and every RefreshHours
│   ├── BuildPipeline.cs        the build steps, status
│   ├── Options.cs              all settings (section "Epg")
│   ├── appsettings.json        defaults: filters, matching, sources, output
│   ├── StatusPage.cs           status page (/)
│   ├── GuidePage.cs            guide page (/guide)
│   ├── Xtream/                 Xtream API client
│   ├── Sources/                downloading and reading source files
│   ├── Matching/               name normalization, countries, aliases, filter, matcher, overrides
│   ├── Storage/                SQLite programme history
│   ├── Output/                 XMLTV, M3U, reports, guide data
│   └── Xmltv/                  XMLTV helpers (time format, reading)
├── tests/EpgBuilder.Tests/     unit tests (normalization, matching rules, output)
├── config/overrides.json       manual fixes (mounted at /config)
├── Dockerfile                  multi-stage build, runs as non-root
├── docker-compose.yml          build from source
├── deploy/docker-compose.yml   run from the packed image
├── pack.ps1                    build image and fill dist\epg-builder
└── .env.example                template for .env
```

Run the tests:

```sh
dotnet test
```

One build without the web server (files in `./data/output`). Use absolute paths, because `dotnet run` switches
to the project folder:

```sh
Epg__DataDir="$PWD/data" Epg__ConfigDir="$PWD/config" \
Epg__Xtream__BaseUrl=... Epg__Xtream__Username=... Epg__Xtream__Password=... \
  dotnet run --project src/EpgBuilder -- --once
```

Run the web server locally without an immediate build: add `Epg__RunOnStartup=false` and
`ASPNETCORE_URLS=http://localhost:5099`, and leave out `-- --once`.

## Disclaimer

EPG Builder is an independent, open-source **EPG (TV guide) tool**. It is not a streaming service.

- It does **not** provide, host, sell, share or redistribute TV channels, streams, playlists or subscriptions.
- It is **not affiliated** with Strong 8K, TiviMate or any other IPTV provider, app or EPG source. Names are
  only used to describe compatibility.
- It only reads the channel list of a subscription **you already have**, and combines it with free, publicly
  available guide data (epgshare01, epg.pw, iptv-org). The optional `playlist.m3u` only re-lists your own
  subscription's channels for your own TiviMate, on your own network.
- The author does **not support or endorse illegal IPTV services**. You are responsible for making sure the
  services you use are legal and licensed where you live, and for respecting the terms of the EPG sources.
- The software is provided as is, without warranty (see [LICENSE](LICENSE)).

## Contributing

Contributions are welcome: bug reports, wrong or missing matches, support for other providers' naming, and code.
Read [CONTRIBUTING.md](CONTRIBUTING.md) first, and follow the [Code of Conduct](CODE_OF_CONDUCT.md). Found a
security problem, such as a way credentials could leak? Don't open a public issue; see [SECURITY.md](SECURITY.md).

**Never post your `.env`, provider login, `playlist.m3u` or stream URLs in an issue.**

## License

[MIT](LICENSE). The EPG data itself comes from the sources listed under [How it works](#3-download-the-sources)
and is subject to their terms.

---

## ☕ Support

If you find this project useful, consider [buying me a coffee](https://ko-fi.com/sahinozd) — it helps keep the project maintained.
