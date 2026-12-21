using System.Text.Json;
using ClaudeUsage;
using NUnit.Framework;

namespace ClaudeUsage.Tests;

public class UsageTests
{
	private static UsageClient.Result ParseFile(string file)
	{
		using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, file)));
		return UsageClient.Parse(doc.RootElement, "pro");
	}

	[Test]
	public void Parses_real_response_shape()
	{
		var r = ParseFile("usage-sample.json");
		Assert.That(r.Status, Is.EqualTo(UsageStatus.Ok));
		Assert.That(r.Snapshot!.Session!.Percent, Is.EqualTo(2.1));
		Assert.That(r.Snapshot.Week!.ResetsAt, Is.EqualTo(DateTimeOffset.Parse("2026-12-23T14:00:00+00:00")));
		Assert.That(r.Snapshot.ModelWeek!.Label, Is.EqualTo("Fable"));
		Assert.That(r.Snapshot.WarningAt, Is.EqualTo(75));
		Assert.That(r.Snapshot.CriticalAt, Is.EqualTo(90));
	}

	[Test]
	public void Falls_back_to_legacy_fields()
	{
		using var doc = JsonDocument.Parse("""{"five_hour":{"utilization":42,"resets_at":"2026-12-21T11:20:00Z"},"seven_day":{"utilization_pct":91}}""");
		var r = UsageClient.Parse(doc.RootElement, null);
		Assert.That(r.Snapshot!.Session!.Percent, Is.EqualTo(42));
		Assert.That(r.Snapshot.Week!.Percent, Is.EqualTo(91));
	}

	[Test]
	public void Unknown_shape_is_an_error_not_a_guess()
	{
		using var doc = JsonDocument.Parse("""{"something_else":1}""");
		Assert.That(UsageClient.Parse(doc.RootElement, null).Status, Is.EqualTo(UsageStatus.Error));
	}

	[TestCase(10, "#22c55e")]
	[TestCase(75, "#eab308")]
	[TestCase(89.9, "#eab308")]
	[TestCase(90, "#ef4444")]
	public void Colour_follows_thresholds(double pct, string colour)
		=> Assert.That(UsageIntegration.Colour(pct, 75, 90), Is.EqualTo(colour));

	[TestCase(0, "now")]
	[TestCase(30, "<1m")]
	[TestCase(45 * 60, "45m")]
	[TestCase(80 * 60, "1h 20m")]
	[TestCase(52 * 3600, "2d 4h")]
	public void Countdown_format(int seconds, string expected)
		=> Assert.That(UsageIntegration.Countdown(TimeSpan.FromSeconds(seconds)), Is.EqualTo(expected));

	[Test]
	public void Variables_read_from_snapshot()
	{
		var snap = ParseFile("usage-sample.json").Snapshot;
		var now = DateTimeOffset.Parse("2026-12-21T10:00:00+00:00");
		Assert.That(UsageIntegration.Read("session_pct", snap, "ok", now).Value, Is.EqualTo(2.0));
		Assert.That(UsageIntegration.Read("session_left_pct", snap, "ok", now).Value, Is.EqualTo(98.0));
		Assert.That(UsageIntegration.Read("session_reset_in", snap, "ok", now).Value, Is.EqualTo("1h 20m"));
		Assert.That(UsageIntegration.Read("week_color", snap, "ok", now).Value, Is.EqualTo("#22c55e"));
		Assert.That(UsageIntegration.Read("model_week_name", snap, "ok", now).Value, Is.EqualTo("Fable"));
		Assert.That(UsageIntegration.Read("summary", snap, "ok", now).Value, Is.EqualTo("5h 2% · Wk 0%"));
		Assert.That(UsageIntegration.Read("week_pct", null, "signed_out", now), Is.SameAs(MacroDeck.Sdk.Variables.VariableReading.Unavailable));
		Assert.That(UsageIntegration.Read("week_color", null, "signed_out", now).Value, Is.EqualTo("#6b7280"));
	}
}
