namespace FullScreenClickRepro;

public enum Scenario
{
	// The app runs its window full screen (a kiosk or presentation app), then the user clicks the video's full-screen button three times
	AppFullScreen,

	// The user shows the video full screen, the app restores its window (its own Escape key), then the user clicks the button twice
	AppRestoresWindow,

	// The app never changes its window: the user clicks the button twice
	Control
}

public static class ScenarioSettings
{
	public const string ScenarioVariable = "REPRO_SCENARIO";

	public const string ResultsDirectoryVariable = "REPRO_RESULTS_DIR";

	// Null when the app was started by hand: it then shows its buttons and waits for the user
	public static Scenario? Current { get; } = Parse(Environment.GetEnvironmentVariable(ScenarioVariable));

	public static string GetName(Scenario scenario) => scenario switch
	{
		Scenario.AppFullScreen => "app-full-screen",
		Scenario.AppRestoresWindow => "app-restores-window",
		Scenario.Control => "control",
		_ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null)
	};

	static Scenario? Parse(string? value) => value switch
	{
		null or "" => null,
		"app-full-screen" => Scenario.AppFullScreen,
		"app-restores-window" => Scenario.AppRestoresWindow,
		"control" => Scenario.Control,
		_ => throw new InvalidOperationException($"Set {ScenarioVariable} to app-full-screen, app-restores-window or control (was '{value}').")
	};
}
