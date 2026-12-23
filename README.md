# Claude Usage for Mac — Macro Deck 3 plugin

<a href="https://macro-deck.app/store/io.tokiolabs.claude-usage">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png">
    <img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Light.png" height="56">
  </picture>
</a>

Shows your Claude plan usage on Macro Deck tiles: the **5-hour** limit, the **weekly** limit and the
**per-model weekly** limit (e.g. Fable/Opus), each as percent used/left, time to reset, reset time and a
colour. Built for Macro Deck 3.1 on macOS (Apple Silicon).

Published by tokiolabs.

## Requirements

- A Mac with Apple Silicon (M1 or later).
- Macro Deck 3.1 or later.
- [Claude Code](https://claude.com/claude-code) installed and signed in with a Claude plan (Pro or Max).
  The plan's limits are what the plugin shows; an API key login has no such limits.

## Install

In Macro Deck open **Plugins**, search the Store for **Claude Usage for Mac** and install it. The
widgets and variables are ready right away; if Claude Code has never shown its usage on this Mac,
the tiles say "use Claude Code once" until it has. If Claude Code is not signed in, they say so.

To remove it: Macro Deck → Plugins → Claude Usage for Mac → Uninstall. It leaves nothing behind.

## How it works

- Claude Code keeps a copy of your plan usage in its own config file, `~/.claude.json`
  (`cachedUsageUtilization`), and updates it while you use it. Every **minute** the plugin reads that
  copy: the 5-hour, weekly and per-model weekly limits, their reset times and the warning levels.
- When the copy is more than **5 minutes** old (or you tap a widget), the plugin runs
  `claude -p /usage`, Claude Code's own usage command, so Claude Code refreshes it. That command sends
  no prompt and uses none of your plan. It runs with hooks turned off and saves no session, so it does
  not show up in your Claude Code history or in other tools that watch your sessions.
- The plugin never reads your login, the Keychain or any token, and sends nothing over the network
  itself. It only reads the usage fields of `~/.claude.json` and never writes to it.
- If the copy stays old after that, the plugin runs `claude auth status` to see whether Claude Code is
  signed in (it reads only the yes/no answer). Signed out, the tiles say **"sign in: run claude in
  Terminal"**: open Terminal, run `claude` and sign in with your Claude account. Not installed, they say
  "install Claude Code".
- A limit whose reset time has passed shows 0 % until Claude Code reports the new window.
- Countdowns are recomputed every 30 s.
- Colours use the thresholds Claude Code reports (`meter`: warning 75 %, critical 90 % today):
  green below warning, yellow from warning, red from critical, grey when unknown.

## Ready-made widgets (1.1)

In Macro Deck: add a widget and pick one of these from **Select Widget Type**:

| Widget | Shows |
|---|---|
| Claude 5-hour | ring with % used, colour by level, time until reset |
| Claude weekly | the same for the weekly limit, with the reset day and time |
| Claude weekly (model) | the per-model weekly limit (e.g. Fable), if the plan has one |
| Claude overview | 5-hour and weekly rings side by side, plus the model limit |

Tapping a widget refreshes (at most once a minute) unless you give it your own action. Background and
text colour come from the widget's normal appearance settings. Previews: `macrodeck-plugin preview render
--project src/ClaudeUsage` (sample numbers).

![The four widgets on a real deck](docs/widgets.png)

## Variables

All names start with `claude_usage_`. In a tile label write `{{ vars.claude_usage_week_pct }} %`.

| For each of `session` (5-hour), `week`, `model_week` | |
|---|---|
| `…_pct` | percent used (0–100) |
| `…_left_pct` | percent left |
| `…_reset_in` | time to reset: `45m`, `1h 20m`, `2d 4h` |
| `…_reset_at` | reset time, local: `14:00` today, else `Mon 14:00` |
| `…_severity` | `normal`, `warning`, `critical` |
| `…_color` | `#22c55e` / `#eab308` / `#ef4444` / grey `#6b7280` (Color variable, for tile backgrounds) |

Plus `claude_usage_model_week_name` (e.g. `Fable`), `_summary` (`5h 42% · Wk 61%`), `_plan`, `_status`
(`ok`, `no_data`, `signed_out`, `no_claude`, `error`, `starting`), `_updated` (when Claude Code last fetched the usage) and
`_status_color` (green when that was under 15 minutes ago, grey otherwise).

Action: **Refresh Claude usage** (ask Claude Code for fresh numbers now; at most once a minute).

## Tile examples

- One value: label 1 `Week`, label 2 `{{ vars.claude_usage_week_pct }} %`, background bound to
  `claude_usage_week_color`.
- Several values: label 1 `5h {{ vars.claude_usage_session_pct }}%`, label 2 `↻ {{ vars.claude_usage_session_reset_in }}`,
  label 3 `Wk {{ vars.claude_usage_week_pct }}%`.
- Button action **Refresh Claude usage** on any tile to update immediately.

## Build

Needs the .NET 10 SDK and the Macro Deck CLI (`dotnet tool install --global MacroDeck.Plugin.Cli --version 3.1.2`).

```sh
cd src/ClaudeUsage
macrodeck-plugin build --output ../../dist      # -> dist/io.tokiolabs.claude-usage-<version>.macroDeckPlugin
cd ../.. && dotnet test                         # parser / formatting tests
macrodeck-plugin test --artifact dist/io.tokiolabs.claude-usage-<version>.macroDeckPlugin   # conformance
```

## Develop

Turn on Developer Mode in Macro Deck, then run `dotnet run --launch-profile "Macro Deck - Real Host"` in
`src/ClaudeUsage` and approve the pairing prompt. A GitHub release runs `.github/workflows/release.yml`,
which builds, tests, runs the conformance suite and uploads the build to the Creator Portal.

## License

MIT, see [LICENSE](LICENSE). AI assistance, as the manifest's `ai` block declares:

- **Icon:** made with AI assistance.
- **Store banner** ([docs/store-banner.png](docs/store-banner.png)): the layout (icon, name, three
  bullet points) was made with AI assistance; the deck in it is a real, unedited screenshot from a phone,
  only cropped by the frame.
- **Screenshots** (the Store screenshots and the picture in this README): real, unedited captures of the
  plugin running on a deck in the Macro Deck app; at most cropped. No AI was used for them.

Not affiliated with or endorsed by Anthropic or Macro Deck.
