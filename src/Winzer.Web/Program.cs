using DrawnUi.Draw;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using Winzer.Ui;
using Winzer.Web;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped(services => (IJSInProcessRuntime)services.GetRequiredService<IJSRuntime>());
builder.Services.AddScoped<BrowserSaveStore>();

// Freie Schriften mit den Laufweiten von Segoe UI und Georgia; gebaut von tools/webschriften/schriften.py
DrawnExtensions.RegisterFont(Theme.Sans, FontWeight.Regular, "fonts/Selawik-Regular.ttf");
DrawnExtensions.RegisterFont(Theme.Sans, FontWeight.Bold, "fonts/Selawik-Bold.ttf");
DrawnExtensions.RegisterFont(Theme.Serif, FontWeight.Regular, "fonts/Gelasio-Regular.ttf");
DrawnExtensions.RegisterFont(Theme.Serif, FontWeight.Bold, "fonts/Gelasio-Bold.ttf");
foreach (var name in Theme.Fallback.Split(", ")) DrawnExtensions.RegisterFont(name, $"fonts/{name}.ttf");

// Tasten nimmt App selbst entgegen; die Tastatur von DrawnUi bleibt aus, sonst käme jede doppelt
var host = await builder.UseDrawnUiAsync(new DrawnUiStartupSettings { UseDesktopKeyboard = false });
await host.RunAsync();
