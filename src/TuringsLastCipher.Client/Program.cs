using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using TuringsLastCipher.Client;
using TuringsLastCipher.Ui;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The web client is served by the API itself, so the API is same-origin.
builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<IGameApi, RemoteGameApi>();
// The web build has no trial: every chapter is open.
builder.Services.AddSingleton<ILicense, FullLicense>();

await builder.Build().RunAsync();
