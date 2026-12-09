using OpenRailed.Relay;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;

if (args is ["--healthcheck"])
{
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    var port = Environment.GetEnvironmentVariable("PORT") ?? Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")?.Split(';')[0] ?? "10000";
    try
    {
        using var response = await client.GetAsync("http://127.0.0.1:" + port + "/health");
        Environment.ExitCode = response.IsSuccessStatusCode ? 0 : 1;
    }
    catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { Environment.ExitCode = 1; }
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(builder.Configuration.GetSection("RelayLimits").Get<RelayLimits>() ?? new RelayLimits());
builder.Services.AddSingleton<RelayHub>();
var trustedProxies = builder.Configuration.GetSection("TrustedProxies").Get<string[]>() ?? [];
if (trustedProxies.Length > 0)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
        options.ForwardLimit = 1;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var value in trustedProxies)
        {
            if (!IPAddress.TryParse(value, out var address)) throw new InvalidOperationException("TrustedProxies must contain explicit proxy IP addresses.");
            options.KnownProxies.Add(address);
        }
    });
}
var app = builder.Build();
var hub = app.Services.GetRequiredService<RelayHub>();
if (int.TryParse(builder.Configuration["VerificationLifetimeSeconds"], out var seconds) && seconds is >= 1 and <= 600)
{
    app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
    {
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        app.Lifetime.StopApplication();
    }));
}
if (trustedProxies.Length > 0) app.UseForwardedHeaders();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });
app.MapGet("/health", () => Results.Json(new { Service = "OpenRailed Relay", Protocol = OpenRailed.Runtime.Compatibility.CloudProtocol.Version }));
app.Map("/session", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
    using var lease = hub.ReserveConnection(context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown", out var rejection);
    if (lease is null)
    {
        context.Response.StatusCode = rejection == "capacity" ? 503 : 429;
        context.Response.Headers["X-OpenRailed-Rejection"] = rejection;
        context.Response.Headers.RetryAfter = "30";
        await context.Response.WriteAsJsonAsync(new { Error = rejection }, context.RequestAborted);
        return;
    }
    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await hub.Serve(socket, context.RequestAborted, lease);
});
app.Run();

public partial class Program { }
