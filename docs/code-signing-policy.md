# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

ROSHIQ is a free, open-source (MIT) assistant for Dota 2 on Windows: in-game hints, draft and item builds,
and a post-match review. Source code: https://github.com/Baramobatare-hash/ROSHIQ

## What is signed

Only binaries built by GitHub Actions from this public repository are signed:

- `Roshiq.exe` and the project's own assemblies (`Roshiq.*.dll`)
- the installer `Roshiq-Setup-<version>.exe`
- the files inside `Roshiq-Portable-<version>.zip`

Third-party libraries keep their original signatures (or none) and are not signed with this certificate.
Every signing request is approved manually by an approver listed below.

## Team roles

- Authors and committers: [Baramobatare-hash](https://github.com/Baramobatare-hash) and [contributors](https://github.com/Baramobatare-hash/ROSHIQ/graphs/contributors)
- Reviewers: [Baramobatare-hash](https://github.com/Baramobatare-hash)
- Approvers: [Baramobatare-hash](https://github.com/Baramobatare-hash)

All team members use multi-factor authentication for GitHub and SignPath.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested
by the user or the person installing or operating it.

- Game data comes only from Dota 2 Game State Integration (an official Valve mechanism) on the local computer.
  The draft helper reads the hero portraits visible on the user's own screen. ROSHIQ does not read game memory,
  inject code or press keys.
- Online features are optional and can be turned off with one setting. When enabled, ROSHIQ requests public data
  from OpenDota (api.opendota.com), public Steam profile data (steamcommunity.com), item icons from Valve's CDN,
  and app and data updates from GitHub (hero builds, meta and lane statistics prepared weekly from OpenDota
  and STRATZ by a GitHub Action in this repository).
- Linking Steam uses the official Steam OpenID sign-in page; ROSHIQ only receives the Steam ID and never sees a password.
- The AI match review works only when online features are enabled and the user requests a review. It sends the review numbers and a trimmed
  copy of the public match from OpenDota, without nicknames or Steam IDs, to the ROSHIQ server
  (Cloudflare Workers AI). The answer is stored locally with the review.
- Match history and settings are stored on the user's computer. The diagnostics report is created only on request,
  has Steam IDs and keys removed, and is never sent automatically.
- Anonymous usage count (since 0.42, only when online features are enabled, can be turned off separately):
  once a day the app sends a random install number generated on the computer, the app version and the UI language
  to the ROSHIQ server. No nickname, Steam ID or match data; the server stores only a hash of the number and reports
  only aggregate counts.
- Achievement contest (since 0.43, only when the user presses "Check and join"): the Steam account number and,
  if entered, a Telegram username are sent to the ROSHIQ server to check achievements against public OpenDota matches
  and to contact the winner.
- Every network request is listed in the app's network log.

## Releases

Signed releases are published in [GitHub Releases](https://github.com/Baramobatare-hash/ROSHIQ/releases)
together with `SHA256SUMS.txt`.
