using Microsoft.Extensions.Logging;
using TuringsLastCipher.Ui;

namespace TuringsLastCipher.Maui;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		builder.Services.AddMauiBlazorWebView();

		// A native HttpClient, not the browser's fetch: no CORS preflight, so the API needs no
		// cross-origin configuration for the app. Mobile networks stall, hence the timeout.
		builder.Services.AddSingleton(_ =>
		{
			var http = new HttpClient
			{
				BaseAddress = new Uri(ApiConfig.BaseUrl),
				Timeout = TimeSpan.FromSeconds(20)
			};
			if (ApiConfig.ApiKey is { } key)
				http.DefaultRequestHeaders.Add("X-Api-Key", key);
			return http;
		});
		// The game runs on the device; the server is contacted only for the assistant's wording.
		builder.Services.AddSingleton<IGameApi, LocalGameApi>();
		// Scoped, because the web view's IJSRuntime is.
		builder.Services.AddScoped<SavedGame>();
		// Only the Windows Store build sells a trial; elsewhere the app is bought up front.
#if WINDOWS
		builder.Services.AddSingleton<ILicense, StoreLicense>();
#else
		builder.Services.AddSingleton<ILicense, FullLicense>();
#endif

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
