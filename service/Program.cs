using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 4096;
    options.Limits.MaxConcurrentConnections = 128;
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHostedService<Relay>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress is { } ip ? RelayServer.SourceKey(ip) : "", _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = 180, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();
app.UseRateLimiter();
SignIn.Map(app);
await app.RunAsync();

sealed class Relay : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var address = IPAddress.Parse(Environment.GetEnvironmentVariable("ORPHANS_BIND") ?? "127.0.0.1");
        int port = int.Parse(Environment.GetEnvironmentVariable("ORPHANS_PORT") ?? "38642");
        using var listener = new TcpListener(address, port);
        listener.Start(64);
        await new RelayServer().RunAsync(listener, stop);
    }
}
