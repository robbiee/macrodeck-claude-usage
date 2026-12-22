namespace ClaudeUsage;

/// <summary>One limit from the cached usage (5-hour session, weekly, or a per-model weekly limit).</summary>
internal sealed record LimitReading(double Percent, DateTimeOffset? ResetsAt, string Severity, string? Label = null);

/// <summary>The last good reading of Claude Code's usage cache, plus its thresholds. FetchedAt is when
/// Claude Code fetched it.</summary>
internal sealed record UsageSnapshot(
	LimitReading? Session,
	LimitReading? Week,
	LimitReading? ModelWeek,
	double WarningAt,
	double CriticalAt,
	string? Plan,
	DateTimeOffset FetchedAt);

/// <summary>Why the last poll did or didn't produce a snapshot. Shown as the status variable.</summary>
internal enum UsageStatus
{
	Starting,
	Ok,
	NoData,
	Error
}
