using System.Text.Json;
using ClaudeUsage.Widgets;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;

namespace ClaudeUsage;

/// <summary>Ready-made deck widgets: Claude 5-hour, weekly, weekly (model) and overview.</summary>
public sealed partial class UsageIntegration : IWidgetTypeProvider, IUiProvider
{
	private static readonly TimeSpan WidgetTick = TimeSpan.FromSeconds(30);
	private readonly Dictionary<string, string> _widgetTypeIds = new(StringComparer.Ordinal);

	/// <summary>Raised after every poll, good or not.</summary>
	internal event EventHandler? UsageChanged;

	string IWidgetTypeProvider.ProviderName => "Claude Usage";

	public IReadOnlyList<WidgetTypeDescriptor> GetWidgetTypes() => UsageWidgetTypes.All;

	async Task IWidgetTypeProvider.InitializeAsync(IWidgetTypeProviderContext context, CancellationToken cancellationToken)
	{
		foreach (var descriptor in UsageWidgetTypes.All)
		{
			var registration = await context.RegisterWidgetTypeAsync(descriptor, cancellationToken);
			_widgetTypeIds[descriptor.Id] = registration.WidgetTypeId;
			_logger.Information("Registered widget type {LocalId} as {QualifiedId}.", descriptor.Id, registration.WidgetTypeId);
		}
	}

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
	];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		var surface = request.Surface;
		IUiSession? session = surface.Kind is UiSurfaceKinds.Widget or UiSurfaceKinds.Preview ? CreateWidgetSession(surface) : null;
		return Task.FromResult(session);
	}

	private UiViewSession? CreateWidgetSession(UiSurface surface)
	{
		if (LocalWidgetId(Attribute(surface, UiWidgetSurfaceAttributes.WidgetType) ?? "") is not { } localId) return null;
		var cornerRadius = surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.CornerRadius, out var r)
			&& r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out var radius) ? radius : 16;

		// The widget picker draws a sample: show made-up numbers instead of the real ones.
		if (surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.Sample, out var sample) && sample.ValueKind == JsonValueKind.True)
		{
			var demo = new UiState<UsageWidgetModel>(SampleModel());
			return new UiViewSession(new UiView(surface, UsageWidgetView.Build(localId, demo, cornerRadius)));
		}

		string? background = null, text = null;
		if (surface.Attributes.TryGetValue(UiWidgetSurfaceAttributes.Data, out var data) && data.ValueKind == JsonValueKind.Object)
		{
			var appearance = UiWidgetAppearance.Read(data);
			background = NonEmpty(appearance.BackgroundColor);
			text = NonEmpty(appearance.LabelColor);
		}

		UsageWidgetModel Compute() => UsageWidgetModel.Build(_snapshot, _status, DateTimeOffset.Now, background, text);
		var state = new UiState<UsageWidgetModel>(Compute());
		var view = new UiView(surface, UsageWidgetView.Build(localId, state, cornerRadius));

		void Refresh() { try { state.Set(Compute()); } catch (Exception ex) { _logger.Warning(ex, "Widget refresh failed."); } }
		void OnUsage(object? sender, EventArgs e) => Refresh();
		UsageChanged += OnUsage;
		// Countdowns move without a new reading.
		var timer = new Timer(_ => Refresh(), null, WidgetTick, WidgetTick);

		return new UiViewSession(view, onDispose: () =>
		{
			UsageChanged -= OnUsage;
			timer.Dispose();
		});
	}

	internal static UsageWidgetModel SampleModel()
	{
		var now = DateTimeOffset.Now;
		var snap = new UsageSnapshot(
			new LimitReading(42, now.AddMinutes(80), "normal", "5-hour"),
			new LimitReading(78, now.AddDays(3), "warning", "Week"),
			new LimitReading(12, now.AddDays(3), "normal", "Fable"),
			75, 90, "pro", now);
		return UsageWidgetModel.Build(snap, "ok", now, null, null);
	}

	private string? LocalWidgetId(string widgetTypeAttribute)
	{
		foreach (var (localId, qualifiedId) in _widgetTypeIds)
		{
			if (string.Equals(widgetTypeAttribute, qualifiedId, StringComparison.Ordinal)) return localId;
		}
		foreach (var descriptor in UsageWidgetTypes.All)
		{
			if (UsageWidgetTypes.Matches(widgetTypeAttribute, descriptor.Id)) return descriptor.Id;
		}
		return null;
	}

	private static string? Attribute(UiSurface surface, string key) =>
		surface.Attributes.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
