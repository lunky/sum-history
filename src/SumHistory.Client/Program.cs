using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Refit;
using SumHistory.Client.Api;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthenticationStateDeserialization();

builder.Services.AddScoped<ApiErrors>();
builder.Services.AddTransient<AntiforgeryHandler>();
var baseAddress = new Uri(builder.HostEnvironment.BaseAddress);
builder.Services.AddRefitGeneratedClient<ISumsApi>(ApiJson.Default)
    .ConfigureHttpClient(client => client.BaseAddress = baseAddress)
    .AddHttpMessageHandler<AntiforgeryHandler>();
builder.Services.AddRefitGeneratedClient<IAdminApi>(ApiJson.Default)
    .ConfigureHttpClient(client => client.BaseAddress = baseAddress)
    .AddHttpMessageHandler<AntiforgeryHandler>();

await builder.Build().RunAsync();
