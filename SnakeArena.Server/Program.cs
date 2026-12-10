using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using SnakeArena.Network.Contracts;
using SnakeArena.Network.Rooms;
using SnakeArena.Core.Storage;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://127.0.0.1:5055");
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSingleton<IMatchResultStore>(_ => new JsonMatchResultStore(
    builder.Configuration["ResultsPath"] ?? Path.Combine(
        builder.Environment.ContentRootPath, "Data", "Results")));
builder.Services.AddHostedService<MatchTicker>();
var app = builder.Build();
app.UseWebSockets();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapPost("/rooms", (CreateRoomRequest request, RoomRegistry rooms) => Execute(() => rooms.Create(request)));
app.MapPost("/rooms/{code}/join", (string code, JoinRoomRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.Join(request with { RoomCode = code })));
app.MapPost("/rooms/{code}/ready", (string code, ReadyRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.SetReady(code, request)));
app.MapPost("/rooms/{code}/start", (string code, StartRoomRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.Start(code, request)));
app.MapGet("/rooms/{code}", (string code, RoomRegistry rooms) => Execute(() => rooms.Get(code)));
app.MapGet("/rooms/{code}/snapshot", (string code, RoomRegistry rooms) => Execute(() => rooms.Snapshot(code)));
app.MapGet("/results", (IMatchResultStore results) => Results.Ok(results.List()));
app.MapGet("/results/{id:guid}", (Guid id, IMatchResultStore results) =>
    results.Get(id) is { } result ? Results.Ok(result) : Results.NotFound());

app.Map("/rooms/{code}/stream", async (HttpContext context, string code, RoomRegistry rooms) =>
{
    if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
    try { rooms.Get(code); }
    catch (KeyNotFoundException) { context.Response.StatusCode = 404; return; }
    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var previous = "";
    using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
    try
    {
        do
        {
            var room = rooms.Get(code);
            var snapshot = rooms.Snapshot(code);
            var result = rooms.PublishedResult(code);
            var key = $"{room.Participants.Count}:{room.Participants.Count(p => p.Ready)}:{room.Started}:{room.Tick}:{result?.Id}";
            if (key != previous)
            {
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new RoomUpdate(room, snapshot, result)));
                await socket.SendAsync(bytes, WebSocketMessageType.Text, true, context.RequestAborted);
                previous = key;
            }
        } while (socket.State == WebSocketState.Open && await timer.WaitForNextTickAsync(context.RequestAborted));
    }
    catch (OperationCanceledException) { }
    catch (WebSocketException) { }
});

app.Run();

static IResult Execute<T>(Func<T> action)
{
    try { return Results.Ok(action()); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (UnauthorizedAccessException ex) { return Results.Json(new { error = ex.Message }, statusCode: 403); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}

public sealed class MatchTicker(RoomRegistry rooms, IMatchResultStore results) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(160));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            foreach (var code in rooms.ActiveCodes())
            {
                var snapshot = rooms.Advance(code);
                if (snapshot?.IsFinished == true && rooms.Result(code) is { } result)
                {
                    results.Save(result);
                    rooms.MarkResultSaved(code);
                }
            }
    }
}
