using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ClaudeUsage;

/// <summary>
/// Reads Claude Code's login from the macOS Keychain and asks Anthropic for the current usage.
/// The login is held in memory only for the one request: never logged, stored or sent anywhere but
/// api.anthropic.com. The endpoint is the one Claude Code's /usage uses; it is undocumented, so the
/// parser is defensive and reports a missing field instead of guessing.
/// </summary>
internal sealed class UsageClient(HttpClient http)
{
	private const string KeychainService = "Claude Code-credentials";
	private static readonly Uri UsageUri = new("https://api.anthropic.com/api/oauth/usage");

	internal sealed record Result(UsageStatus Status, UsageSnapshot? Snapshot, string Detail, TimeSpan? RetryAfter = null);

	public async Task<Result> FetchAsync(CancellationToken ct)
	{
		var (token, expiresAt, plan, keychainError) = await ReadLoginAsync(ct);
		if (token is null)
		{
			return new Result(UsageStatus.SignedOut, null, keychainError ?? "no Claude Code login in the Keychain");
		}
		if (expiresAt is { } exp && exp < DateTimeOffset.UtcNow)
		{
			// Claude Code refreshes its own login when it next runs; this plugin never does.
			return new Result(UsageStatus.TokenExpired, null, "Claude Code login expired; open Claude Code to refresh it");
		}

		using var request = new HttpRequestMessage(HttpMethod.Get, UsageUri);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		token = null;

		using var response = await http.SendAsync(request, ct);
		if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
		{
			return new Result(UsageStatus.SignedOut, null, $"usage endpoint said {(int)response.StatusCode}");
		}
		if (response.StatusCode == HttpStatusCode.TooManyRequests)
		{
			var h = response.Headers.RetryAfter;
			TimeSpan? retry = h?.Delta ?? (h?.Date is { } d ? d - DateTimeOffset.UtcNow : null);
			return new Result(UsageStatus.RateLimited, null, $"usage endpoint said 429, retry after {retry?.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) ?? "?"} s", retry);
		}
		if (!response.IsSuccessStatusCode)
		{
			return new Result(UsageStatus.Error, null, $"usage endpoint said {(int)response.StatusCode}");
		}

		await using var body = await response.Content.ReadAsStreamAsync(ct);
		using var doc = await JsonDocument.ParseAsync(body, cancellationToken: ct);
		return Parse(doc.RootElement, plan);
	}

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

	/// <summary>Runs /usr/bin/security (the Keychain item's own access list allows it) and returns the
	/// access token. Nothing from here is logged.</summary>
	private static async Task<(string? Token, DateTimeOffset? ExpiresAt, string? Plan, string? Error)> ReadLoginAsync(CancellationToken ct)
	{
		var psi = new ProcessStartInfo("/usr/bin/security")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false
		};
		psi.ArgumentList.Add("find-generic-password");
		psi.ArgumentList.Add("-s");
		psi.ArgumentList.Add(KeychainService);
		psi.ArgumentList.Add("-w");

		using var process = Process.Start(psi);
		if (process is null) return (null, null, null, "could not start /usr/bin/security");
		var stdout = await process.StandardOutput.ReadToEndAsync(ct);
		await process.StandardError.ReadToEndAsync(ct);
		await process.WaitForExitAsync(ct);
		if (process.ExitCode != 0) return (null, null, null, $"Keychain read failed (security exit {process.ExitCode})");

		try
		{
			using var doc = JsonDocument.Parse(stdout);
			if (!doc.RootElement.TryGetProperty("claudeAiOauth", out var oauth)) return (null, null, null, "Keychain item has no claudeAiOauth");
			var token = Text(oauth, "accessToken");
			DateTimeOffset? expires = Number(oauth, "expiresAt") is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms) : null;
			return (token, expires, Text(oauth, "subscriptionType"), token is null ? "Keychain item has no accessToken" : null);
		}
		catch (JsonException)
		{
			return (null, null, null, "Keychain item is not JSON");
		}
	}
}
