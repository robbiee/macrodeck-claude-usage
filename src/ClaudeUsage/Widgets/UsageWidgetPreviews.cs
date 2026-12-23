using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Previews;
using MacroDeck.Ui.Runtime;

namespace ClaudeUsage.Widgets;

/// <summary>Sample renders for `macrodeck-plugin preview render` (made-up numbers, no network).</summary>
internal static class UsageWidgetPreviews
{
	private const int CornerRadius = 22;

	private static UiElement Of(string id, UsageWidgetModel model) =>
		UsageWidgetView.Build(id, new UiState<UsageWidgetModel>(model), CornerRadius);

	[UiPreview("5-hour", View = nameof(UsageWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement Session() => Of(UsageWidgetTypes.SessionId, UsageIntegration.SampleModel());

	[UiPreview("Weekly (warning)", View = nameof(UsageWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement Week() => Of(UsageWidgetTypes.WeekId, UsageIntegration.SampleModel());

	[UiPreview("Weekly (model)", View = nameof(UsageWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement ModelWeek() => Of(UsageWidgetTypes.ModelWeekId, UsageIntegration.SampleModel());

	[UiPreview("Overview", View = nameof(UsageWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement Overview() => Of(UsageWidgetTypes.OverviewId, UsageIntegration.SampleModel());

	[UiPreview("No data yet", View = nameof(UsageWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement NoData() => Of(UsageWidgetTypes.SessionId, UsageWidgetModel.Build(null, "no_data", DateTimeOffset.Now, null, null));

	[UiPreview("Signed out", View = nameof(UsageWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement SignedOut() => Of(UsageWidgetTypes.SessionId, UsageWidgetModel.Build(null, "signed_out", DateTimeOffset.Now, null, null));

	[UiPreview("Overview signed out", View = nameof(UsageWidgetView), Profile = UiPreviewProfiles.Widget)]
	public static UiElement OverviewSignedOut() => Of(UsageWidgetTypes.OverviewId, UsageWidgetModel.Build(null, "signed_out", DateTimeOffset.Now, null, null));
}
