using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FullScreenClickRepro;

// Clicks MediaElement's own full-screen button (the template's FullWindowButton) through UI Automation, as Narrator, the keyboard and the
// toolkit's device tests do, and records the window's presenter and where the video is after every step.
static class SelfTest
{
	const string FullWindowButtonName = "FullWindowButton";

	static readonly TimeSpan templateTimeout = TimeSpan.FromSeconds(20);
	static readonly TimeSpan changeTimeout = TimeSpan.FromSeconds(5);
	static readonly TimeSpan pollInterval = TimeSpan.FromMilliseconds(50);

	// Lets the popup and the window finish their layout, so that the recorded sizes are final
	static readonly TimeSpan settleTime = TimeSpan.FromSeconds(1);

	public static async Task RunAndExitAsync(MainPage page, Scenario scenario)
	{
		try
		{
			var steps = await RunAsync(page, scenario);
			WriteResults(page, scenario, steps);
			Environment.Exit(0);
		}
		catch (Exception exception)
		{
			WriteError(scenario, exception);
			Environment.Exit(1);
		}
	}

	public static string DescribeState(MainPage page)
	{
		if (page.Video.Handler?.PlatformView is not MauiMediaElement view)
		{
			return "The video has no handler yet.";
		}

		var isVideoInPage = view.Children.OfType<MediaPlayerElement>().Any();
		return $"Window presenter: {page.GetAppWindow().Presenter.Kind}. Video: {(isVideoInPage ? "in the page" : "shown full screen")}.";
	}

	static async Task<List<StepResult>> RunAsync(MainPage page, Scenario scenario)
	{
		var appWindow = page.GetAppWindow();
		var view = page.Video.Handler?.PlatformView as MauiMediaElement ?? throw new InvalidOperationException("The MediaElement has no Windows handler.");
		var videoElement = view.Children.OfType<MediaPlayerElement>().Single();

		var clicksReceived = 0;
		var countedButtons = new HashSet<AppBarButton>();
		var steps = new List<StepResult>();

		void Record(string step, bool didStepChangeAnything) =>
			steps.Add(Observe(step, didStepChangeAnything, appWindow, view, videoElement, clicksReceived));

		async Task ClickTheFullScreenButtonAsync(int clickNumber)
		{
			var button = await FindFullWindowButtonAsync(videoElement);
			if (countedButtons.Add(button))
			{
				button.Click += (_, _) => clicksReceived++;
			}

			var presenterBeforeClick = appWindow.Presenter.Kind;
			var wasVideoInPageBeforeClick = view.Children.Contains(videoElement);

			InvokeThroughUIAutomation(button);

			// Every click changes the window's presenter, the video's place or both (on 12.0.0 and with a fix alike), so this wait ends as
			// soon as the click has run; a click that changed nothing is recorded as such
			var didClickChangeAnything = await WaitUntilAsync(() =>
				clicksReceived >= clickNumber
				&& (appWindow.Presenter.Kind != presenterBeforeClick || view.Children.Contains(videoElement) != wasVideoInPageBeforeClick));

			await Task.Delay(settleTime);
			Record($"click {clickNumber}", didClickChangeAnything);
		}

		async Task SetWindowPresenterAsync(AppWindowPresenterKind presenterKind, string step)
		{
			appWindow.SetPresenter(presenterKind);

			var didPresenterChange = await WaitUntilAsync(() => (appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen) == (presenterKind is AppWindowPresenterKind.FullScreen));

			await Task.Delay(settleTime);
			Record(step, didPresenterChange);
		}

		await FindFullWindowButtonAsync(videoElement);
		Record("start", didStepChangeAnything: false);

		switch (scenario)
		{
			case Scenario.AppFullScreen:
				await SetWindowPresenterAsync(AppWindowPresenterKind.FullScreen, "the app made the window full screen");
				await ClickTheFullScreenButtonAsync(1);
				await ClickTheFullScreenButtonAsync(2);
				await ClickTheFullScreenButtonAsync(3);
				break;

			case Scenario.AppRestoresWindow:
				await ClickTheFullScreenButtonAsync(1);
				await SetWindowPresenterAsync(AppWindowPresenterKind.Default, "the app restored the window");
				await ClickTheFullScreenButtonAsync(2);
				await ClickTheFullScreenButtonAsync(3);
				break;

			case Scenario.Control:
				await ClickTheFullScreenButtonAsync(1);
				await ClickTheFullScreenButtonAsync(2);
				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
		}

		return steps;
	}

	static StepResult Observe(string step, bool didStepChangeAnything, AppWindow appWindow, MauiMediaElement view, MediaPlayerElement videoElement, int clicksReceived)
	{
		var isVideoInFullScreenPopup = VisualTreeHelper.GetOpenPopupsForXamlRoot(view.XamlRoot)
			.Any(popup => popup.Child is Panel popupPanel && popupPanel.Children.Contains(videoElement));
		var display = DeviceDisplay.Current.MainDisplayInfo;

		return new StepResult(
			step,
			didStepChangeAnything,
			clicksReceived,
			appWindow.Presenter.Kind.ToString(),
			view.Children.Contains(videoElement),
			isVideoInFullScreenPopup,
			Math.Round(videoElement.ActualWidth),
			Math.Round(videoElement.ActualHeight),
			Math.Round(display.Width / display.Density),
			Math.Round(display.Height / display.Density),
			DescribeIcon(FindFullWindowButton(videoElement)?.Icon));
	}

	static async Task<AppBarButton> FindFullWindowButtonAsync(MediaPlayerElement videoElement)
	{
		var deadline = DateTime.UtcNow + templateTimeout;
		AppBarButton? button;
		while ((button = FindFullWindowButton(videoElement)) is null)
		{
			if (DateTime.UtcNow > deadline)
			{
				throw new InvalidOperationException($"MediaElement's {FullWindowButtonName} was not found within {templateTimeout.TotalSeconds} s.");
			}

			await Task.Delay(pollInterval);
		}

		return button;
	}

	// The button lives in the template of the transport controls, which MediaElement replaces with its own on Windows
	static AppBarButton? FindFullWindowButton(MediaPlayerElement videoElement) => FindDescendantFullWindowButton(videoElement.TransportControls);

	static AppBarButton? FindDescendantFullWindowButton(Microsoft.UI.Xaml.DependencyObject parent)
	{
		for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
		{
			var child = VisualTreeHelper.GetChild(parent, index);
			if (child is AppBarButton { Name: FullWindowButtonName } button)
			{
				return button;
			}

			if (FindDescendantFullWindowButton(child) is AppBarButton descendantButton)
			{
				return descendantButton;
			}
		}

		return null;
	}

	static void InvokeThroughUIAutomation(AppBarButton button)
	{
		var peer = FrameworkElementAutomationPeer.CreatePeerForElement(button);
		var invokeProvider = (IInvokeProvider)peer.GetPattern(PatternInterface.Invoke);
		invokeProvider.Invoke();
	}

	static async Task<bool> WaitUntilAsync(Func<bool> isDone)
	{
		var deadline = DateTime.UtcNow + changeTimeout;
		while (!isDone())
		{
			if (DateTime.UtcNow > deadline)
			{
				return false;
			}

			await Task.Delay(pollInterval);
		}

		return true;
	}

	static string DescribeIcon(IconElement? icon) => icon switch
	{
		FontIcon fontIcon when fontIcon.Glyph.Length > 0 => "FontIcon " + ((int)fontIcon.Glyph[0]).ToString("X4", CultureInfo.InvariantCulture),
		SymbolIcon symbolIcon => "SymbolIcon " + symbolIcon.Symbol,
		null => "no icon",
		_ => icon.GetType().Name
	};

	[DllImport("user32.dll")]
	static extern IntPtr GetForegroundWindow();

	static string GetResultsDirectory()
	{
		var directory = Environment.GetEnvironmentVariable(ScenarioSettings.ResultsDirectoryVariable) ?? Path.Combine(AppContext.BaseDirectory, "results");
		Directory.CreateDirectory(directory);
		return directory;
	}

	static string GetPackageVersion(Type typeInPackage) =>
		typeInPackage.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
		?? typeInPackage.Assembly.GetName().Version?.ToString()
		?? "unknown";

	static void WriteResults(MainPage page, Scenario scenario, IReadOnlyList<StepResult> steps)
	{
		var results = new
		{
			Scenario = ScenarioSettings.GetName(scenario),
			MediaElementVersion = GetPackageVersion(typeof(CommunityToolkit.Maui.Views.MediaElement)),
			MauiControlsVersion = GetPackageVersion(typeof(Microsoft.Maui.Controls.Application)),
			IsAppWindowInTheForeground = GetForegroundWindow() == WinRT.Interop.WindowNative.GetWindowHandle(page.GetPlatformWindow()),
			Steps = steps
		};

		var directory = GetResultsDirectory();
		File.WriteAllText(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
		File.WriteAllText(Path.Combine(directory, "marker.txt"), $"REPRO_RESULT scenario={results.Scenario} " + string.Join(" | ", steps.Select(DescribeStep)));
	}

	static string DescribeStep(StepResult step) =>
		$"{step.Step}: window={step.WindowPresenter}, video={(step.IsVideoInFullScreenPopup ? "full screen" : step.IsVideoInPage ? "in the page" : "not found")}, icon={step.ButtonIcon}, clicks={step.ClicksReceived}";

	static void WriteError(Scenario scenario, Exception exception) =>
		File.WriteAllText(Path.Combine(GetResultsDirectory(), "error.txt"), $"REPRO_ERROR scenario={ScenarioSettings.GetName(scenario)} {exception}");
}

sealed record StepResult(
	string Step,
	bool DidStepChangeAnything,
	int ClicksReceived,
	string WindowPresenter,
	bool IsVideoInPage,
	bool IsVideoInFullScreenPopup,
	double VideoWidth,
	double VideoHeight,
	double ScreenWidth,
	double ScreenHeight,
	string ButtonIcon);
