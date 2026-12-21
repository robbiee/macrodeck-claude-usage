namespace ClaudeUsage.Widgets;

/// <summary>One ring: which limit, how full, what colour, and the line under it.</summary>
internal sealed record GaugeModel(string Title, double? Percent, string Color, string Caption)
{
	public double Level => Percent is { } p ? Math.Clamp(p, 0, 100) / 100.0 : 0;

	public string PercentText => Percent is { } p ? $"{Math.Round(p):0}%" : "–";
}

/// <summary>What a widget shows. Built from the latest reading; immutable so the UI can diff it.</summary>
internal sealed record UsageWidgetModel(
	GaugeModel Session,
	GaugeModel Week,
	GaugeModel? ModelWeek,
	string? Notice,
	string? BackgroundColor,
	string? TextColor)
{
	public GaugeModel For(string localId) => localId switch
	{
		UsageWidgetTypes.WeekId => Week,
		UsageWidgetTypes.ModelWeekId => ModelWeek ?? Week with { Title = "Model week", Percent = null, Color = UsageIntegration.Grey, Caption = "none" },
		_ => Session,
	};

	public static UsageWidgetModel Build(UsageSnapshot? snap, string status, DateTimeOffset now, string? background, string? text)
	{
		// A message replaces the reset line when the numbers can't be trusted or there are none yet.
		var notice = status switch
		{
			"signed_out" => "sign in to Claude Code",
			"login_expired" => "Claude Code login expired",
			"starting" when snap is null => "loading…",
			"rate_limited" when snap is null => "waiting…",
			"error" when snap is null => "no data",
			_ => null,
		};

		GaugeModel Gauge(string title, LimitReading? limit, bool resetAtClock)
		{
			if (snap is null || limit is null)
			{
				return new GaugeModel(title, null, UsageIntegration.Grey, notice ?? "–");
			}

			var caption = notice ?? (limit.ResetsAt is { } r
				? "↻ " + (resetAtClock ? UsageIntegration.ResetAt(r, now) : UsageIntegration.Countdown(r - now))
				: "");
			var color = notice is null ? UsageIntegration.Colour(limit.Percent, snap.WarningAt, snap.CriticalAt) : UsageIntegration.Grey;
			return new GaugeModel(title, limit.Percent, color, caption);
		}

		return new UsageWidgetModel(
			Gauge("5-hour", snap?.Session, resetAtClock: false),
			Gauge("Week", snap?.Week, resetAtClock: true),
			snap?.ModelWeek is { } mw ? Gauge(mw.Label is { Length: > 0 } n ? $"{n} week" : "Model week", mw, resetAtClock: true) : null,
			notice,
			background,
			text);
	}
}
