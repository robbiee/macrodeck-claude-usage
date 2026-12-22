# Claude Usage — Macro Deck 3 plugin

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

## How it works

- Every **5 minutes** the plugin reads Claude Code's login from the macOS Keychain (item
  `Claude Code-credentials`, via `/usr/bin/security`) and calls `GET https://api.anthropic.com/api/oauth/usage`
  — the endpoint Claude Code's `/usage` uses. It is **undocumented** and may change; the parser reads the
  `limits[]` list and falls back to `five_hour` / `seven_day`. If neither is there, `status` becomes `error`
  and the last good numbers stay.
- The login is used for that one request only: never logged, written to disk or sent anywhere but
  `api.anthropic.com`. The plugin never refreshes the login; Claude Code does that when it runs. If the login
  has expired, `status` is `login_expired` until you next use Claude Code.
- Countdowns are recomputed every 30 s between polls, without extra requests. Rate limited → waits 15 min.
- Colours use the thresholds Anthropic sends (`meter`: warning 75 %, critical 90 % today):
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
--project src/ClaudeUsage` (sample numbers, no network).

![widgets](docs/widgets.png)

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
(`ok`, `signed_out`, `login_expired`, `rate_limited`, `error`, `starting`), `_updated` (time of the last good
read) and `_status_color` (green when fresh, grey otherwise).

Action: **Refresh Claude usage** (fetch now; at most once a minute).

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

## Install, update, remove

- **Install / update:** bump `version` in `src/ClaudeUsage/manifest.json`, build, then open the
  `.macroDeckPlugin` file with Macro Deck (Plugins → install from file). It is **unsigned**: Macro Deck asks you
  to confirm and marks it "unverified" — expected for a private plugin. macOS may ask once to allow Keychain
  access ("security wants to use … Claude Code-credentials"): choose **Always Allow**.
- **Remove:** Macro Deck → Plugins → Claude Usage → Uninstall. Nothing else is left behind (no files, no
  Keychain changes).
- **Develop without installing:** turn on Developer Mode in Macro Deck, then
  `dotnet run --launch-profile "Macro Deck - Real Host"` in `src/ClaudeUsage` and approve the pairing prompt.

## License

MIT, see [LICENSE](LICENSE). The icon and store screenshot were made with AI assistance, as the
manifest's `ai` block declares. Not affiliated with or endorsed by Anthropic or Macro Deck.
