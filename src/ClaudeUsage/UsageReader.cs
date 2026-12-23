using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace ClaudeUsage;

/// <summary>
/// Reads the usage Claude Code caches in its own config file (~/.claude.json,
/// "cachedUsageUtilization"). No login, token or Keychain item is touched, and the plugin sends no
/// request of its own. When the cache is old, <see cref="RefreshAsync"/> runs <c>claude -p /usage</c>,
/// which makes Claude Code refresh it (hooks off, no session saved).
/// </summary>
internal sealed class UsageReader(string configPath)
{
	internal sealed record Result(UsageStatus Status, UsageSnapshot? Snapshot, string Detail);

	/// <summary>~/.claude.json, or $CLAUDE_CONFIG_DIR/.claude.json when that is set.</summary>
	public static string DefaultConfigPath()
	{
		var dir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
		return string.IsNullOrEmpty(dir)
			? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude.json")
			: Path.Combine(dir, ".claude.json");
	}

	public async Task<Result> ReadAsync(CancellationToken ct)
	{
		if (!File.Exists(configPath)) return new Result(UsageStatus.NoData, null, "no ~/.claude.json: Claude Code not set up");
		try
		{
			await using var file = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using var doc = await JsonDocument.ParseAsync(file, cancellationToken: ct);
			return ParseConfig(doc.RootElement, DateTimeOffset.UtcNow);
		}
		catch (JsonException)
		{
			// Claude Code may be writing the file at this moment; the next read gets it.
			return new Result(UsageStatus.Error, null, "~/.claude.json could not be parsed");
		}
		catch (IOException ex)
		{
			return new Result(UsageStatus.Error, null, ex.GetType().Name);
		}
	}

	/// <summary>Parses the whole config file: the cached usage, when it was fetched, and the plan.</summary>
	internal static Result ParseConfig(JsonElement config, DateTimeOffset now)
	{
		if (!config.TryGetProperty("cachedUsageUtilization", out var cache) || cache.ValueKind != JsonValueKind.Object
			|| !cache.TryGetProperty("utilization", out var usage) || usage.ValueKind != JsonValueKind.Object)
		{
			return new Result(UsageStatus.NoData, null, "Claude Code has not cached any usage yet");
		}

		var r = Parse(usage, PlanName(config));
		if (r.Snapshot is null) return r;
		var at = Number(cache, "fetchedAtMs") is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms) : now;
		var s = r.Snapshot;
		return r with
		{
			Snapshot = s with
			{
				Session = Expire(s.Session, now),
				Week = Expire(s.Week, now),
				ModelWeek = Expire(s.ModelWeek, now),
				FetchedAt = at
			}
		};
	}

	/// <summary>A window whose reset time has passed starts again from zero.</summary>
	internal static LimitReading? Expire(LimitReading? l, DateTimeOffset now)
		=> l is { ResetsAt: { } r } && r <= now ? l with { Percent = 0, ResetsAt = null, Severity = "normal" } : l;

	/// <summary>"claude_max" → "max", "claude_pro" → "pro"; null when not shown.</summary>
	private static string? PlanName(JsonElement config)
		=> config.TryGetProperty("oauthAccount", out var a) && a.ValueKind == JsonValueKind.Object
			&& Text(a, "organizationType") is { Length: > 0 } t
				? (t.StartsWith("claude_", StringComparison.Ordinal) ? t["claude_".Length..] : t)
				: null;

internal static Result Parse(JsonElement root, string? plan)
	{
		double warning = 75, critical = 90;
		if (root.TryGetProperty("meter", out var meter) && meter.ValueKind == JsonValueKind.Object)
		{
			warning = Number(meter, "warning") ?? warning;
			critical = Number(meter, "critical") ?? critical;
		}

		LimitReading? session = null, week = null, modelWeek = null;

		// Preferred shape: the "limits" list (kind, percent, severity, resets_at, scope).
		if (root.TryGetProperty("limits", out var limits) && limits.ValueKind == JsonValueKind.Array)
		{
			foreach (var l in limits.EnumerateArray())
			{
				var kind = Text(l, "kind");
				var pct = Number(l, "percent_precise") ?? Number(l, "percent");
				if (pct is null) continue;
				var reading = new LimitReading(pct.Value, Time(l, "resets_at"), Text(l, "severity") ?? "normal");
				switch (kind)
				{
					case "session": session ??= reading; break;
					case "weekly_all": week ??= reading; break;
					case "weekly_scoped":
						var name = l.TryGetProperty("scope", out var scope) && scope.ValueKind == JsonValueKind.Object
							&& scope.TryGetProperty("model", out var model) && model.ValueKind == JsonValueKind.Object
								? Text(model, "display_name") : null;
						modelWeek ??= reading with { Label = name ?? Text(l, "scope_key") };
						break;
				}
			}
		}

		// Older shape: five_hour / seven_day objects with utilization (0-100).
		session ??= Legacy(root, "five_hour");
		week ??= Legacy(root, "seven_day");
		modelWeek ??= Legacy(root, "seven_day_opus") is { } opus ? opus with { Label = "Opus" } : null;

		if (session is null && week is null)
		{
			return new Result(UsageStatus.Error, null, "response has neither limits[] nor five_hour/seven_day");
		}
		var snapshot = new UsageSnapshot(session, week, modelWeek, warning, critical, plan, DateTimeOffset.UtcNow);
		return new Result(UsageStatus.Ok, snapshot, "ok");
	}

	private static LimitReading? Legacy(JsonElement root, string name)
	{
		if (!root.TryGetProperty(name, out var o) || o.ValueKind != JsonValueKind.Object) return null;
		var pct = Number(o, "utilization") ?? Number(o, "utilization_pct");
		return pct is null ? null : new LimitReading(pct.Value, Time(o, "resets_at"), "normal");
	}

	private static double? Number(JsonElement o, string name)
		=> o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

	private static string? Text(JsonElement o, string name)
		=> o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

	private static DateTimeOffset? Time(JsonElement o, string name)
		=> Text(o, name) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
			? t : null;

	// ---- refresh ---------------------------------------------------------------------------------

	private static readonly string[] Candidates =
	[
		"~/.local/bin/claude", "~/.claude/local/claude", "/opt/homebrew/bin/claude", "/usr/local/bin/claude",
		"~/.npm-global/bin/claude", "~/.bun/bin/claude"
	];

	/// <summary>The claude command: the usual install places, then PATH. Null when not installed.</summary>
	public static string? FindClaude()
	{
		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		foreach (var c in Candidates)
		{
			var path = c.StartsWith('~') ? home + c[1..] : c;
			if (File.Exists(path)) return path;
		}
		foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
		{
			var path = Path.Combine(dir, "claude");
			if (File.Exists(path)) return path;
		}
		return null;
	}

	/// <summary>
	/// Runs <c>claude -p /usage</c> so Claude Code refreshes its cache. /usage is a local command: it
	/// sends no prompt and uses none of the plan. Hooks are turned off for this run (so it does not show
	/// up as a session anywhere) and no session file is saved. Output is discarded.
	/// </summary>
	public static async Task<string> RefreshAsync(CancellationToken ct)
	{
		var run = await RunClaudeAsync(["-p", "/usage", "--no-session-persistence", "--settings", """{"disableAllHooks":true}"""], ct);
		return run.Outcome;
	}

	/// <summary>Whether Claude Code is installed and signed in.</summary>
	internal enum Login { SignedIn, SignedOut, NotInstalled, Unknown }

	/// <summary>
	/// Asks Claude Code whether it is signed in (<c>claude auth status</c>). Only the "loggedIn" field of
	/// the answer is read; the rest is discarded and never logged.
	/// </summary>
	public static async Task<Login> LoginStatusAsync(CancellationToken ct)
	{
		var run = await RunClaudeAsync(["auth", "status"], ct);
		return run.Outcome == "claude command not found" ? Login.NotInstalled : ParseLogin(run.Output);
	}

	internal static Login ParseLogin(string output)
	{
		try
		{
			using var doc = JsonDocument.Parse(output);
			return doc.RootElement.TryGetProperty("loggedIn", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
				? (v.GetBoolean() ? Login.SignedIn : Login.SignedOut)
				: Login.Unknown;
		}
		catch (JsonException)
		{
			return Login.Unknown;
		}
	}

	private static async Task<(string Outcome, string Output)> RunClaudeAsync(string[] args, CancellationToken ct)
	{
		var claude = FindClaude();
		if (claude is null) return ("claude command not found", "");

		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		var work = Path.Combine(Path.GetTempPath(), "macrodeck-claude-usage");
		Directory.CreateDirectory(work);

		var psi = new ProcessStartInfo(claude)
		{
			WorkingDirectory = work,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false
		};
		foreach (var a in args) psi.ArgumentList.Add(a);
		// Macro Deck may start plugins with a short PATH; an npm install of claude needs node on it.
		psi.Environment["PATH"] = string.Join(':', $"{home}/.local/bin", "/opt/homebrew/bin", "/usr/local/bin",
			Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin");

		using var process = Process.Start(psi);
		if (process is null) return ("could not start claude", "");
		process.StandardInput.Close();
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timeout.CancelAfter(TimeSpan.FromSeconds(60));
		try
		{
			var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
			var errors = process.StandardError.ReadToEndAsync(timeout.Token);
			await process.WaitForExitAsync(timeout.Token);
			await Task.WhenAll(output, errors);
			return (process.ExitCode == 0 ? "ok" : $"claude exit {process.ExitCode}", output.Result);
		}
		catch (OperationCanceledException)
		{
			try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
			if (ct.IsCancellationRequested) throw;
			return ("claude timed out", "");
		}
	}
}
