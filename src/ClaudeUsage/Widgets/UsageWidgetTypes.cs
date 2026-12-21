using MacroDeck.Localization;
using MacroDeck.Sdk.Widgets;

namespace ClaudeUsage.Widgets;

/// <summary>The ready-made widgets this plugin adds to Macro Deck's Select Widget Type list.</summary>
internal static class UsageWidgetTypes
{
	public const string SessionId = "session";
	public const string WeekId = "week";
	public const string ModelWeekId = "model-week";
	public const string OverviewId = "overview";

	public static bool Matches(string widgetTypeAttribute, string localId) =>
		string.Equals(widgetTypeAttribute, localId, StringComparison.Ordinal)
		|| widgetTypeAttribute.EndsWith("::" + localId, StringComparison.Ordinal);

	public static IReadOnlyList<WidgetTypeDescriptor> All =>
	[
		Type(SessionId, "Claude 5-hour", "Your Claude 5-hour limit as a ring: percent used, colour by level, time until it resets. Tap to refresh."),
		Type(WeekId, "Claude weekly", "Your Claude weekly limit as a ring: percent used, colour by level, when it resets. Tap to refresh."),
		Type(ModelWeekId, "Claude weekly (model)", "The per-model weekly limit (e.g. Fable) as a ring, when your plan has one. Tap to refresh."),
		Type(OverviewId, "Claude overview", "5-hour and weekly limits side by side, plus the per-model weekly limit when there is one. Tap to refresh."),
	];

	private static WidgetTypeDescriptor Type(string id, string name, string description) =>
		new(id, LocalizedText.FromLiteral(name), LocalizedText.FromLiteral(description),
			DefaultData: "{}", DataSchema: Schema, HasConfiguration: false)
		{
			SupportsFlows = true,
			DefaultShortPressAction = new WidgetDefaultAction(RefreshAction.ActionId),
			AppearanceProperties = [WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.LabelColor],
		};

	private const string Schema = """
		{
		  "$schema": "https://json-schema.org/draft/2020-12/schema",
		  "type": "object",
		  "properties": {
		    "backgroundColor": { "type": "string", "description": "The widget's background, #rrggbb or transparent. Absent means the deck's own tile face." },
		    "labelColor": { "type": "string", "description": "The text colour, #rrggbb. Absent means the theme's text colours." },
		    "flows": { "type": "array", "description": "The actions a press runs, edited in the widget's action list." },
		    "border": { "type": "object", "properties": { "style": { "type": "string" }, "color": { "type": "string" } } }
		  }
		}
		""";
}
