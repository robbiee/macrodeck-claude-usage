using System.Globalization;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Variables;
using Serilog;

namespace ClaudeUsage;

/// <summary>
/// Publishes Claude usage (5-hour session, weekly, per-model weekly) as Macro Deck variables, so any
/// tile can show any single value, several values, or take its colour from a *_color variable.
/// Polls the usage endpoint every 5 minutes; countdowns are recomputed on every read, so they tick
/// between polls without extra requests.
/// </summary>
public sealed partial class UsageIntegration : IPluginIntegration, IVariableProvider
{
	internal static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(5);
	private static readonly TimeSpan BackoffInterval = TimeSpan.FromMinutes(15);
	private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(30);

	internal const string Green = "#22c55e", Yellow = "#eab308", Red = "#ef4444", Grey = "#6b7280";

	private readonly ILogger _logger;
	private readonly UsageClient _client;
	private readonly SemaphoreSlim _pollLock = new(1, 1);
	private IIntegrationContext? _context;
	private CancellationTokenSource? _cts;

	private volatile UsageSnapshot? _snapshot;
	private volatile string _status = "starting";
	private DateTimeOffset _lastPoll = DateTimeOffset.MinValue;

	public UsageIntegration(ILogger logger)
	{
		_logger = logger.ForContext<UsageIntegration>();
		var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
		http.DefaultRequestHeaders.UserAgent.ParseAdd("macrodeck-claude-usage/1.0");
		_client = new UsageClient(http);
		Actions = [new RefreshAction(this)];
		Variables = BuildVariables();
	}

	public IReadOnlyList<IActionDefinition> Actions { get; }

	public IReadOnlyList<VariableDefinition> Variables { get; }

	public Task InitializeAsync(IIntegrationContext context)
	{
		_context = context;
		_cts = new CancellationTokenSource();
		_ = Task.Run(() => PollLoopAsync(_cts.Token));
		return Task.CompletedTask;
	}

	public Task ShutdownAsync()
	{
		_cts?.Cancel();
		_context = null;
		return Task.CompletedTask;
	}

	private async Task PollLoopAsync(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			var wait = await PollOnceAsync(ct);
			try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; }
		}
	}

	/// <summary>One poll. Returns how long to wait before the next one: the normal interval, or when
	/// rate limited the server's Retry-After (kept between 1 and 60 minutes), else 15 minutes.</summary>
	internal async Task<TimeSpan> PollOnceAsync(CancellationToken ct, bool force = false)
	{
		if (!await _pollLock.WaitAsync(0, ct)) return PollInterval;
		try
		{
			// A forced refresh (button) still never asks more than once a minute.
			if (force && DateTimeOffset.UtcNow - _lastPoll < TimeSpan.FromMinutes(1)) return PollInterval;
			_lastPoll = DateTimeOffset.UtcNow;

			UsageClient.Result result;
			try { result = await _client.FetchAsync(ct); }
			catch (OperationCanceledException) when (ct.IsCancellationRequested) { return PollInterval; }
			catch (Exception ex) { result = new UsageClient.Result(UsageStatus.Error, null, ex.GetType().Name); }

			if (result.Snapshot is not null) _snapshot = result.Snapshot;
			var status = StatusText(result.Status);
			if (status != _status || result.Status != UsageStatus.Ok)
			{
				_logger.Information("Usage poll: {Status} ({Detail})", status, result.Detail);
			}
			_status = status;

			UsageChanged?.Invoke(this, EventArgs.Empty);
			if (_context is { } context)
			{
				try { await context.Variables.RequestRefreshAsync(ct); } catch (Exception) { /* host will read on its own schedule */ }
			}
			if (result.Status != UsageStatus.RateLimited) return PollInterval;
			var retry = result.RetryAfter ?? BackoffInterval;
			return retry < TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : retry > TimeSpan.FromMinutes(60) ? TimeSpan.FromMinutes(60) : retry;
		}
		finally
		{
			_pollLock.Release();
		}
	}

	private static string StatusText(UsageStatus s) => s switch
	{
		UsageStatus.Ok => "ok",
		UsageStatus.SignedOut => "signed_out",
		UsageStatus.TokenExpired => "login_expired",
		UsageStatus.RateLimited => "rate_limited",
		UsageStatus.Starting => "starting",
		_ => "error"
	};

	// ---- variables -------------------------------------------------------------------------------

	private static VariableDefinition Num(string id, string display, string description, string? unit = "%")
		=> VariableDefinition.Eager("claude_usage_" + id, VariableType.Numeric, decimalPlaces: 0, refreshInterval: ReadInterval) with
		{
			Id = id.Replace('_', '-'),
			DisplayName = LocalizedText.FromLiteral(display),
			Description = LocalizedText.FromLiteral(description),
			Unit = unit,
			SemanticKind = unit == "%" ? VariableSemanticKinds.Percentage : VariableSemanticKinds.None
		};

	private static VariableDefinition Txt(string id, string display, string description)
		=> VariableDefinition.Eager("claude_usage_" + id, VariableType.Text, refreshInterval: ReadInterval) with
		{
			Id = id.Replace('_', '-'),
			DisplayName = LocalizedText.FromLiteral(display),
			Description = LocalizedText.FromLiteral(description)
		};

	private static VariableDefinition Col(string id, string display, string description)
		=> VariableDefinition.Eager("claude_usage_" + id, VariableType.Color, refreshInterval: ReadInterval) with
		{
			Id = id.Replace('_', '-'),
			DisplayName = LocalizedText.FromLiteral(display),
			Description = LocalizedText.FromLiteral(description)
		};

	private static List<VariableDefinition> BuildVariables()
	{
		var list = new List<VariableDefinition>();
		foreach (var (key, label) in new[] { ("session", "Claude 5-hour"), ("week", "Claude weekly"), ("model_week", "Claude weekly (model)") })
		{
			list.Add(Num($"{key}_pct", $"{label} used %", $"{label} limit: percent used."));
			list.Add(Num($"{key}_left_pct", $"{label} left %", $"{label} limit: percent left."));
			list.Add(Txt($"{key}_reset_in", $"{label} resets in", $"Time until the {label} limit resets, e.g. 1h 20m."));
			list.Add(Txt($"{key}_reset_at", $"{label} resets at", $"When the {label} limit resets, local time, e.g. 14:00 or Mon 14:00."));
			list.Add(Txt($"{key}_severity", $"{label} level", "normal, warning or critical."));
			list.Add(Col($"{key}_color", $"{label} colour", "Green below the warning level, yellow from it, red from the critical level, grey when unknown."));
		}
		list.Add(Txt("model_week_name", "Claude weekly (model) name", "Which model the per-model weekly limit applies to, e.g. Fable or Opus."));
		list.Add(Txt("summary", "Claude summary", "Short text: 5h 42% · Wk 61%."));
		list.Add(Txt("plan", "Claude plan", "Your Claude plan, e.g. pro or max."));
		list.Add(Txt("status", "Claude usage status", "ok, signed_out, login_expired, rate_limited, error or starting."));
		list.Add(Txt("updated", "Claude usage updated", "Local time of the last good reading, e.g. 14:05."));
		list.Add(Col("status_color", "Claude usage status colour", "Green when the numbers are fresh, grey otherwise."));
		return list;
	}

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default)
		=> ValueTask.FromResult(Read(localId.Replace('-', '_'), _snapshot, _status, DateTimeOffset.Now));

	internal static VariableReading Read(string id, UsageSnapshot? snap, string status, DateTimeOffset now)
	{
		switch (id)
		{
			case "status": return VariableReading.Of(status);
			case "status_color": return VariableReading.Of(status == "ok" ? Green : Grey);
			case "plan": return snap?.Plan is { } p ? VariableReading.Of(p) : VariableReading.Unavailable;
			case "updated":
				return snap is null ? VariableReading.Unavailable
					: VariableReading.Of(snap.FetchedAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture));
			case "summary":
				if (snap is null) return VariableReading.Unavailable;
				return VariableReading.Of($"5h {Pct(snap.Session)} · Wk {Pct(snap.Week)}");
			case "model_week_name":
				return snap?.ModelWeek?.Label is { } n ? VariableReading.Of(n) : VariableReading.Unavailable;
		}

		var cut = id.LastIndexOf('_');
		string key, field;
		if (id.EndsWith("_left_pct", StringComparison.Ordinal)) { key = id[..^"_left_pct".Length]; field = "left_pct"; }
		else if (id.EndsWith("_reset_in", StringComparison.Ordinal)) { key = id[..^"_reset_in".Length]; field = "reset_in"; }
		else if (id.EndsWith("_reset_at", StringComparison.Ordinal)) { key = id[..^"_reset_at".Length]; field = "reset_at"; }
		else if (cut > 0) { key = id[..cut]; field = id[(cut + 1)..]; }
		else return VariableReading.Unavailable;

		var limit = key switch
		{
			"session" => snap?.Session,
			"week" => snap?.Week,
			"model_week" => snap?.ModelWeek,
			_ => null
		};
		if (field == "color")
		{
			return VariableReading.Of(limit is null || snap is null ? Grey : Colour(limit.Percent, snap.WarningAt, snap.CriticalAt));
		}
		if (limit is null || snap is null) return VariableReading.Unavailable;

		return field switch
		{
			"pct" => VariableReading.Of(Math.Round(limit.Percent), 0, 100, 1),
			"left_pct" => VariableReading.Of(Math.Round(Math.Max(0, 100 - limit.Percent)), 0, 100, 1),
			"reset_in" => limit.ResetsAt is { } r ? VariableReading.Of(Countdown(r - now)) : VariableReading.Unavailable,
			"reset_at" => limit.ResetsAt is { } r2 ? VariableReading.Of(ResetAt(r2, now)) : VariableReading.Unavailable,
			"severity" => VariableReading.Of(Severity(limit.Percent, snap.WarningAt, snap.CriticalAt)),
			_ => VariableReading.Unavailable
		};
	}

	private static string Pct(LimitReading? l) => l is null ? "?" : $"{Math.Round(l.Percent):0}%";

	internal static string Severity(double pct, double warning, double critical)
		=> pct >= critical ? "critical" : pct >= warning ? "warning" : "normal";

	internal static string Colour(double pct, double warning, double critical)
		=> pct >= critical ? Red : pct >= warning ? Yellow : Green;

	internal static string Countdown(TimeSpan t)
	{
		if (t <= TimeSpan.Zero) return "now";
		if (t.TotalMinutes < 1) return "<1m";
		if (t.TotalHours < 1) return $"{(int)t.TotalMinutes}m";
		if (t.TotalDays < 1) return $"{(int)t.TotalHours}h {t.Minutes}m";
		return $"{(int)t.TotalDays}d {t.Hours}h";
	}

	internal static string ResetAt(DateTimeOffset reset, DateTimeOffset now)
	{
		var local = reset.ToLocalTime();
		var today = now.ToLocalTime().Date;
		return local.Date == today
			? local.ToString("HH:mm", CultureInfo.InvariantCulture)
			: local.ToString("ddd HH:mm", CultureInfo.InvariantCulture);
	}
}

/// <summary>Button action: fetch usage now (at most once a minute).</summary>
internal sealed class RefreshAction(UsageIntegration integration) : IActionDefinition
{
	public const string ActionId = "refresh-usage";
	public string Id => ActionId;
	public LocalizedText Name => LocalizedText.FromLiteral("Refresh Claude usage");
	public LocalizedText Description => LocalizedText.FromLiteral("Fetch the current Claude usage now (at most once a minute).");
	public IReadOnlyList<ActionParameter> Parameters { get; } = [];
	public IActionExecutor CreateExecutor() => new Executor(integration);

	private sealed class Executor(UsageIntegration integration) : IActionExecutor
	{
		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			await integration.PollOnceAsync(context.CancellationToken, force: true);
			return ActionResult.Success();
		}
	}
}
