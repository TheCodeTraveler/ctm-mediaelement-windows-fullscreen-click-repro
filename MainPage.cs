using CommunityToolkit.Maui.Views;
using Microsoft.UI.Windowing;

namespace FullScreenClickRepro;

public class MainPage : ContentPage
{
	readonly Label stateLabel = new();

	public MainPage()
	{
		Video = new MediaElement
		{
			ShouldShowPlaybackControls = true,
			ShouldAutoPlay = false,
			WidthRequest = 640,
			HeightRequest = 360,
		};

		// The self-test needs no media: the full-screen button works without a source, and a download could only slow it down
		if (ScenarioSettings.Current is null)
		{
			Video.Source = MediaSource.FromUri("https://test-videos.co.uk/vids/bigbuckbunny/mp4/h264/1080/Big_Buck_Bunny_1080_10s_30MB.mp4");
		}

		var makeWindowFullScreenButton = new Button { Text = "Make the window full screen (as a kiosk app does)" };
		makeWindowFullScreenButton.Clicked += (_, _) => GetAppWindow().SetPresenter(AppWindowPresenterKind.FullScreen);

		// While the video is full screen its popup covers this page, so the app's restore runs on a timer instead of a second button
		var restoreWindowLaterButton = new Button { Text = "Restore the window in 5 seconds (as the app's own Escape key would)" };
		restoreWindowLaterButton.Clicked += async (_, _) =>
		{
			await Task.Delay(TimeSpan.FromSeconds(5));
			GetAppWindow().SetPresenter(AppWindowPresenterKind.Default);
		};

		Content = new VerticalStackLayout
		{
			Padding = 20,
			Spacing = 10,
			Children = { Video, makeWindowFullScreenButton, restoreWindowLaterButton, stateLabel }
		};

		Loaded += OnLoaded;
	}

	public MediaElement Video { get; }

	public Microsoft.UI.Xaml.Window GetPlatformWindow() =>
		Window?.Handler?.PlatformView as Microsoft.UI.Xaml.Window ?? throw new InvalidOperationException("The page is not in a Windows window.");

	public AppWindow GetAppWindow() => GetPlatformWindow().AppWindow;

	async void OnLoaded(object? sender, EventArgs e)
	{
		Loaded -= OnLoaded;

		if (ScenarioSettings.Current is Scenario scenario)
		{
			await SelfTest.RunAndExitAsync(this, scenario);
			return;
		}

		Dispatcher.StartTimer(TimeSpan.FromMilliseconds(500), () =>
		{
			stateLabel.Text = SelfTest.DescribeState(this);
			return true;
		});
	}
}
