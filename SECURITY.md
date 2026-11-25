# Security Policy

## Supported Versions

Currently, only the latest version of this project is actively supported.

## Reporting a Vulnerability

If you discover a security vulnerability, please DO NOT open a public issue.

Instead:

* Contact me directly!

## What to Expect

* You will receive acknowledgment within a few days
* We will investigate and aim to resolve the issue promptly
* If valid, a fix will be released and credited where appropriate

## Scope

This applies to:

* Leaking IPTV credentials (through the web pages, files, logs, the Docker image or the repository)
* The web server and its endpoints
* Dependency vulnerabilities (.NET, SQLite, base images)
* Any misuse that could affect users of this project

## Intended Use

This service is designed for a **home network only**. It has no login, and `/playlist.m3u` contains the
provider login in its stream URLs. Exposing it to the internet (port forwarding, a public reverse proxy,
Tailscale Funnel) is not supported. See *Network and security* in the [README](README.md#network-and-security).

## If Your Credentials Leaked

* Ask your IPTV provider for a new password
* Update `.env` on the server and run `docker compose up -d`
* Remove the leaked copies (files, posts, repository history)
