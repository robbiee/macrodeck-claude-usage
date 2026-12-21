using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;

namespace ClaudeUsage.Widgets;

/// <summary>
/// Draws the widgets with Macro Deck's UI components: an arc gauge like the built-in Gauges widget,
/// the percentage inside it, a title above and the reset time below. Values are bound to the state,
/// so a new reading only patches text and colours.
/// </summary>
internal static class UsageWidgetView
{
	private const double StartAngle = -135, EndAngle = 135, Thickness = 0.1;
	private const double BreathingRoomPx = 8;

	// The tree declares no press event: one would claim the gesture, and the host would then skip the
	// widget's flows and its default refresh action.
	public static UiElement Build(string localId, UiState<UsageWidgetModel> state, int cornerRadius) =>
		localId == UsageWidgetTypes.OverviewId ? Overview(state, cornerRadius) : Single(localId, state, cornerRadius);

	private static UiSize SafeArea(int cornerRadius)
	{
		var inset = Math.Max(BreathingRoomPx, (1 - (1 / Math.Sqrt(2))) * Math.Max(0, cornerRadius));
		return UiSize.Of(UiLength.Capped(inset / UiLength.Cell, inset));
	}

	private static UiValue<string> Background(UiState<UsageWidgetModel> s) =>
		s.Value.BackgroundColor is { } c ? UiValue.Of(c) : UiValue.None<string>();

	private static UiValue<string> TextColor(UiState<UsageWidgetModel> s, string role) =>
		s.Value.TextColor is { } c
			? UiValue.Of(role == UiComponentTextRoles.Primary || c.Length != 7 ? c : c + (role == UiComponentTextRoles.Secondary ? "CC" : "99"))
			: UiValue.None<string>();

	private static UiStack Single(string localId, UiState<UsageWidgetModel> s, int cornerRadius) => new()
	{
		Key = "claude-" + localId,
		Direction = UiComponentDirections.Vertical,
		Align = UiComponentAlignments.Center,
		Justify = UiComponentJustify.Center,
		Fill = true,
		Padding = SafeArea(cornerRadius),
		Background = Background(s),
		Gap = 0.02,
		Children =
		[
			Text("title", () => s.Value.For(localId).Title, 0.12, UiComponentTextRoles.Secondary, s, UiComponentTextWeights.Medium),
			Ring("ring", () => s.Value.For(localId), s, percentSize: 0.19),
			Text("caption", () => s.Value.For(localId).Caption, 0.1, UiComponentTextRoles.Muted, s),
		],
	};

	private static UiStack Overview(UiState<UsageWidgetModel> s, int cornerRadius) => new()
	{
		Key = "claude-overview",
		Direction = UiComponentDirections.Vertical,
		Align = UiComponentAlignments.Stretch,
		Justify = UiComponentJustify.Center,
		Fill = true,
		Padding = SafeArea(cornerRadius),
		Background = Background(s),
		Gap = 0.03,
		Children =
		[
			new UiStack
			{
				Key = "rings",
				Direction = UiComponentDirections.Horizontal,
				Align = UiComponentAlignments.Center,
				Justify = UiComponentJustify.Center,
				Fill = true,
				Gap = 0.04,
				Children = [Column("session", () => s.Value.Session, s), Column("week", () => s.Value.Week, s)],
			},
			Text("model", () => s.Value.Notice ?? (s.Value.ModelWeek is { } m ? $"{m.Title} {m.PercentText}" : ""), 0.09, UiComponentTextRoles.Muted, s),
		],
	};

	private static UiStack Column(string key, Func<GaugeModel> gauge, UiState<UsageWidgetModel> s) => new()
	{
		Key = key,
		Direction = UiComponentDirections.Vertical,
		Align = UiComponentAlignments.Center,
		Justify = UiComponentJustify.Center,
		Fill = true,
		Gap = 0.015,
		Children =
		[
			Ring(key + "-ring", gauge, s, percentSize: 0.11),
			Text(key + "-title", () => gauge().Title, 0.085, UiComponentTextRoles.Secondary, s, UiComponentTextWeights.Medium),
			Text(key + "-caption", () => s.Value.Notice is null ? gauge().Caption : "", 0.075, UiComponentTextRoles.Muted, s),
		],
	};

	private static UiModifier Ring(string key, Func<GaugeModel> gauge, UiState<UsageWidgetModel> s, double percentSize) => new()
	{
		Key = key,
		Fill = true,
		Frame = new UiFrame { AspectRatio = 1 },
		Child = new UiLayer
		{
			Key = key + "-layers",
			Children =
			[
				new UiGauge
				{
					Key = "gauge",
					Fill = true,
					Level = UiValue.From(() => gauge().Level),
					StartAngle = StartAngle,
					EndAngle = EndAngle,
					LevelColor = UiValue.From(() => gauge().Color),
					Thickness = UiSize.FromParent(Thickness),
				},
				new UiStack
				{
					Key = "face",
					Direction = UiComponentDirections.Vertical,
					Justify = UiComponentJustify.Center,
					Align = UiComponentAlignments.Center,
					Children = [Text("pct", () => gauge().PercentText, percentSize, UiComponentTextRoles.Primary, s, UiComponentTextWeights.SemiBold)],
				},
			],
		},
	};

	private static UiTextRun Text(string key, Func<string> text, double size, string role, UiState<UsageWidgetModel> s, string? weight = null) => new()
	{
		Key = key,
		Text = UiText.From(text),
		Size = UiSize.FromBasis(size, 0.9),
		MinSize = UiSize.FromBasis(size * 0.55),
		Role = role,
		Color = TextColor(s, role),
		Weight = weight ?? UiComponentTextWeights.Regular,
		Align = UiComponentAlignments.Center,
		MaxLines = 1,
		Wrap = false,
	};
}
