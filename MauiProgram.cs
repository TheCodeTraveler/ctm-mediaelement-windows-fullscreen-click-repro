using CommunityToolkit.Maui;

namespace FullScreenClickRepro;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
		.UseMauiApp<App>()
		.UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: false)
		.Build();
}
