<p align="center">
  <a href="https://baramobatare-hash.github.io/ROSHIQ/?lang=en"><img src="docs/readme/banner.png" width="100%" alt="ROSHIQ — the right tip at the right minute, a coach after the match. A free Dota 2 assistant for Windows" /></a>
</p>

<p align="center">
  <a href="README.md">Русский</a> &nbsp;·&nbsp; <b>English</b>
</p>

<p align="center">
  <a href="https://github.com/Baramobatare-hash/ROSHIQ/releases/latest"><img src="https://img.shields.io/github/v/release/Baramobatare-hash/ROSHIQ?label=version&style=for-the-badge&labelColor=161412&color=FF8A3D" alt="Version" /></a>
  <a href="https://github.com/Baramobatare-hash/ROSHIQ/releases"><img src="https://img.shields.io/github/downloads/Baramobatare-hash/ROSHIQ/total?label=downloads&style=for-the-badge&labelColor=161412&color=FF8A3D" alt="Downloads" /></a>
  <a href="https://github.com/Baramobatare-hash/ROSHIQ/actions"><img src="https://img.shields.io/github/actions/workflow/status/Baramobatare-hash/ROSHIQ/ci.yml?branch=main&label=tests&style=for-the-badge&labelColor=161412&color=FF8A3D" alt="Tests" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-FF8A3D?style=for-the-badge&labelColor=161412" alt="Windows 10 and 11" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-FF8A3D?style=for-the-badge&labelColor=161412" alt="MIT license" /></a>
</p>

<p align="center">
  ROSHIQ watches your Dota 2 match and speaks up only when it matters: no TP scroll, falling behind on last hits, not enough gold to buy back.<br/>
  After the game, an AI coach finds the mistake that cost you the most and gives you one goal for the next match.
</p>

<p align="center">
  <a href="https://github.com/Baramobatare-hash/ROSHIQ/releases/latest"><img src="https://img.shields.io/badge/Download%20for%20Windows-FF8A3D?style=for-the-badge&logo=windows&logoColor=0A0A0A&labelColor=FF8A3D" height="42" alt="Download for Windows" /></a>
</p>

<p align="center">
  <a href="https://baramobatare-hash.github.io/ROSHIQ/?lang=en"><b>Website</b></a> &nbsp;·&nbsp;
  <a href="https://baramobatare-hash.github.io/ROSHIQ/help.html?lang=en">Help</a> &nbsp;·&nbsp;
  <a href="https://discord.gg/BhZTcTFwuM">Discord</a> &nbsp;·&nbsp;
  <a href="https://www.youtube.com/channel/UC3xilUrjDyh56-WjvLwdOFQ">YouTube</a> &nbsp;·&nbsp;
  <a href="https://t.me/ROSHIQHELP">Telegram</a>
</p>

<br/>

<table>
  <tr>
    <td width="52%" valign="top" align="center">
      <img src="docs/readme/demo.png" alt="ROSHIQ overlay in a match: gold to the next item, the next event and a tip about missed last hits" /><br/>
      <sub><b>In the match.</b> A tip pops up at the right minute; clicks pass through to the game.</sub>
    </td>
    <td width="48%" valign="top" align="center">
      <img src="docs/readme/review.png" alt="Sample match review: score, main mistake, what went well, comparison with your usual numbers and a goal for the next game" /><br/>
      <sub><b>After the match.</b> One main mistake and one goal. Sample with made-up numbers.</sub>
    </td>
  </tr>
</table>

<sub>Screenshots show the Russian interface; the app is fully available in English and picks the language of your Windows on first launch.</sub>

## What it does

<table>
  <tr>
    <td width="33%" valign="top">
      <h3>Before the match</h3>
      <ul>
        <li>Draft: sees the revealed picks and suggests heroes for your role with a short "why".</li>
        <li>Tier list by position for your rank bracket, updated weekly.</li>
        <li>Item builds for every position and game stage.</li>
        <li>Lane results against a specific hero.</li>
      </ul>
    </td>
    <td width="33%" valign="top">
      <h3>In the game</h3>
      <ul>
        <li>Transparent overlay: <kbd>F8</kbd> hides it, clicks pass through to the game.</li>
        <li>Gold to your next item, counting the stash and courier.</li>
        <li>Runes, lotuses, Roshan, "no TP", buyback.</li>
        <li><kbd>Ctrl</kbd>+<kbd>F9</kbd> skips an item that doesn't fit.</li>
      </ul>
    </td>
    <td width="33%" valign="top">
      <h3>After the match</h3>
      <ul>
        <li>Review with a 0–100 score and a minute-by-minute timeline.</li>
        <li>The AI coach compares you with your own games and with other players on the hero.</li>
        <li>Profile: estimated rank before calibration, weekly summary.</li>
        <li>History stays on your computer.</li>
      </ul>
    </td>
  </tr>
</table>

You can also review any match without installing anything — [in the browser](https://baramobatare-hash.github.io/ROSHIQ/app/) or in Telegram via [@RoshiqAppBot](https://t.me/RoshiqAppBot/app).

## Only what the game shows you

<p align="center">
  <img src="docs/readme/how-it-works.svg" width="100%" alt="Dota 2 sends the match state to ROSHIQ on your PC through Game State Integration; ROSHIQ shows the overlay and its window; OpenDota and GitHub are optional" />
</p>

Dota 2 itself sends the match time, your hero, gold and inventory through **Game State Integration** — Valve's official
mechanism, the same one streaming overlays use. The data goes only to your own computer (127.0.0.1). The internet is needed
for statistics, the AI coach and updates, and you can turn it off with one checkbox. Every network request is visible in the app's log.

<table>
  <tr>
    <td valign="top" width="50%">
      <h4>Does</h4>
      <ul>
        <li>uses the data Dota 2 sends on its own;</li>
        <li>shows tips over the game and in its own window;</li>
        <li>optionally uses public OpenDota statistics;</li>
        <li>keeps your history and settings on your PC.</li>
      </ul>
    </td>
    <td valign="top" width="50%">
      <h4>Does not</h4>
      <ul>
        <li>read game memory or inject code;</li>
        <li>press keys or control your hero;</li>
        <li>show anything the game hides from you;</li>
        <li>ask for your Steam password.</li>
      </ul>
    </td>
  </tr>
</table>

## Quick start

1. **Download** `Roshiq-Setup-<version>.exe` from [Releases](https://github.com/Baramobatare-hash/ROSHIQ/releases/latest) and run it.
   No admin rights and no .NET needed. To run without installing, use `Roshiq-Portable-<version>.zip`.
2. **Click "Set up automatically"** in the first-run wizard: it connects Dota 2, finds Steam and shows what worked.
   You can switch the language there too.
3. **Restart Dota 2** in "Borderless window" mode and play. Overlay — <kbd>F8</kbd>, search the app — <kbd>Ctrl</kbd>+<kbd>K</kbd>.

Updates install themselves: the app downloads only what changed (usually a few megabytes) and restarts in a couple of seconds.

> Windows says "Windows protected your PC"? Click "More info" → "Run anyway": the app has no digital signature yet —
> an application for free code signing has been submitted. You can check the file against `SHA256SUMS.txt` in the release; the VirusTotal scan link is in the release notes.
> What the app reads, what it sends online and what it never does: [What ROSHIQ sees and what it doesn't](https://baramobatare-hash.github.io/ROSHIQ/transparency.html?lang=en).

If tips don't appear or you can't see the overlay, see the [Help page](https://baramobatare-hash.github.io/ROSHIQ/help.html?lang=en).

## FAQ

<details>
<summary><b>Can I get banned for this?</b></summary>
<br/>
Nobody can guarantee that: Valve has not reviewed the app. ROSHIQ gets its data through Game State Integration and looks at the draft screen.
It does not touch the game files (except the GSI config file in the <code>cfg</code> folder), does not read memory and does not press anything.
</details>

<details>
<summary><b>Does it need the internet?</b></summary>
<br/>
No. Draft, builds, timers, tips and the match summary work offline. The internet adds OpenDota statistics, the AI coach
and updates. All requests are listed in the <a href="docs/DEVELOPMENT.md#все-сетевые-обращения">developer docs</a> (in Russian).
</details>

<details>
<summary><b>What does the AI coach send to the server?</b></summary>
<br/>
The review numbers and a trimmed copy of the match from OpenDota — no nicknames and no Steam ID. The answer is saved with the review.
</details>

<details>
<summary><b>Is it free?</b></summary>
<br/>
Yes. No subscriptions, no ads, no paid features.
</details>

<details>
<summary><b>Is the app available in English?</b></summary>
<br/>
Yes, the whole interface, tips and reviews. On first launch ROSHIQ uses English unless your Windows is in Russian or a neighbouring language;
you can change it any time in Settings.
</details>

## What's new

The latest version is on the badge above and in [Releases](https://github.com/Baramobatare-hash/ROSHIQ/releases/latest) —
each release has notes in Russian and English. The full history is in [CHANGELOG.md](CHANGELOG.md) (in Russian).

## For developers

C# 12, .NET 8, WPF, xUnit, GitHub Actions, Velopack. Build — `build.cmd`, tests — `dotnet test tests\Roshiq.Tests`.
Project layout, data, network requests and tests are described in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md), releases in [RELEASING.md](RELEASING.md) (both in Russian).
Issues and pull requests in English are welcome.

## License and signing

ROSHIQ is distributed under the [MIT](LICENSE) license. Release signing rules — [Code signing policy](docs/code-signing-policy.md).

---

<sub>ROSHIQ is a fan project and is not affiliated with Valve Corporation. Dota 2 and Steam are trademarks of Valve Corporation. The ROSHIQ icon is a fan stylization, not an official Valve asset.</sub>
