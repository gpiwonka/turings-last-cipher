using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using TuringsLastCipher.Client;
using TuringsLastCipher.Ui;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The web client is served by the API itself, so the API is same-origin.
var baseAddress = new Uri(builder.HostEnvironment.BaseAddress);

// The licence keeps its own plain client for the purchase calls; the game's client carries the
// licence key on every request, which is what lets the server unlock chapters past the trial.
builder.Services.AddSingleton(sp => new WebLicense(new HttpClient { BaseAddress = baseAddress }, sp.GetRequiredService<IJSRuntime>()));
builder.Services.AddSingleton<ILicense>(sp => sp.GetRequiredService<WebLicense>());
builder.Services.AddScoped(sp => new HttpClient(new LicenseHeaderHandler(sp.GetRequiredService<WebLicense>(), new HttpClientHandler()))
{
    BaseAddress = baseAddress,
});
builder.Services.AddScoped<IGameApi, RemoteGameApi>();
builder.Services.AddScoped<SavedGame>();

var host = builder.Build();
await host.Services.GetRequiredService<WebLicense>().LoadAsync();
await host.RunAsync();
