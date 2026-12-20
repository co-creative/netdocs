using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Net.Code.Pdf.Playground;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Fonts are files next to the app (fonts/<name>), fetched the first time a template uses one.
var http = new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) };
builder.Services.AddSingleton(new PlaygroundAssets(
    Samples.Assets,
    Samples.FontNames,
    (name, cancellationToken) => http.GetByteArrayAsync($"fonts/{Uri.EscapeDataString(name)}", cancellationToken)));
await builder.Build().RunAsync();
