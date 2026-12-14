using AReport.Blazor;
using AReport.Blazor.PackageSmoke;
using Microsoft.AspNetCore.Components.Server.Circuits;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<CircuitCounter>();
builder.Services.AddSingleton<CircuitHandler>(services => services.GetRequiredService<CircuitCounter>());
builder.Services.AddAReport();

var app = builder.Build();
app.UseStaticFiles();
app.UseAntiforgery();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
