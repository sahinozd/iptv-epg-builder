# Contributing

Thanks for your interest in contributing! 🎉
Contributions are welcome, but please read this guide before getting started.

## ⚠️ Important Note on Contributions

While contributions are appreciated, please understand:

* This project is maintained in **limited spare time**
* It was built for one specific setup (Strong 8K IPTV + TiviMate); other providers are welcome but not guaranteed to be supported
* There is **no guarantee** that contributions will be reviewed, accepted, or merged quickly
* Some contributions may **not be incorporated at all**, depending on scope and priorities

If you're okay with that - great, you're welcome to contribute 👍

---

## 🧭 Ways to Contribute

You can contribute in several ways:

* Reporting bugs
* Reporting wrong or missing channel matches
* Adding support for another provider's naming (categories, filters)
* Suggesting improvements
* Improving documentation
* Submitting code changes

---

## 🔒 Never Share Your Credentials

This project works with your IPTV login. Before posting anything (issues, logs, screenshots, files):

* **Never** post your `.env`, your provider URL, username or password
* **Never** post `playlist.m3u` or stream URLs: they contain your login
* Logs, `status.json`, `channels.txt`, `unmatched.csv` and `review.csv` are safe to share, but check them first

---

## 🐛 Reporting Issues

Before opening a new issue:

* Check if the issue already exists
* Provide clear steps to reproduce
* Include the relevant part of `docker compose logs` and the messages from the status page
* Include screenshots if applicable

---

## 📺 Reporting Wrong or Missing Matches

Please include:

* The channel key and name (click the channel on the `/guide` page, or see `channels.txt`)
* What it's matched to now, and what it should be (source and channel id, if you know it)
* Whether an override in `config/overrides.json` fixes it

---

## 💡 Suggesting Features

Feature requests are welcome, but keep in mind:

* Not all features will be implemented
* Larger ideas may need discussion first

Please describe:

* The problem you're solving
* Your proposed solution
* Any alternatives considered

---

## 🔧 Submitting Changes

1. Fork the repository
2. Create a new branch:

   ```
   git checkout -b feature/your-feature-name
   ```
3. Make your changes
4. Run the tests: `dotnet test`
5. Keep commits clean and meaningful
6. Push your branch and open a Pull Request

See [ARCHITECTURE.md](ARCHITECTURE.md) for how the solution is structured.

---

## 📋 Pull Request Guidelines

* Clearly describe what your PR does
* Keep changes focused and minimal
* Add a test for matching or normalization changes (`tests/EpgBuilder.Tests/`)
* Link related issues if applicable
* Be open to feedback or requested changes

---

## ⏳ Review Process

* Reviews happen **when time allows**
* There may be delays or no response for a period of time
* If a PR becomes stale, it may be closed

---

## 🚫 What to Expect

* Not all contributions will be merged
* Design or architectural decisions are at the maintainer’s discretion
* The project direction may change over time

---

## 🙏 Thanks

Your time and effort are appreciated - even if your contribution isn't ultimately merged.

---

## ☕ Support

If you find this project useful, consider [buying me a coffee](https://ko-fi.com/sahinozd) — it helps keep the project maintained.
