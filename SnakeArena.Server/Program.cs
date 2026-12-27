using System.Net.WebSockets;
using System.Text.Json;
using SnakeArena.Network.Contracts;
using SnakeArena.Network.Rooms;
using SnakeArena.Core.Storage;

var builder = WebApplication.CreateBuilder(args);
// Сервер запускается обычным пользователем без права записи в журнал Windows.
builder.Logging.ClearProviders().AddConsole().AddDebug();
bool lan = args.Contains("--lan", StringComparer.OrdinalIgnoreCase) && builder.Configuration.GetValue<bool>("lan");
var urls = lan ? LanHost.ChooseUrls() : [builder.Configuration["urls"] ?? "http://127.0.0.1:5055"];
if (lan) builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.UseUrls(urls);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSingleton<IMatchResultStore>(_ => new JsonMatchResultStore(
    builder.Configuration["ResultsPath"] ?? Path.Combine(
        builder.Environment.ContentRootPath, "Data", "Results")));
builder.Services.AddHostedService<MatchTicker>();
var app = builder.Build();
app.UseWebSockets();

// HTTP API принимает действия игроков и выдаёт сохранённую историю. Текущее поле передаётся по отдельному потоку.
app.MapGet("/health", () => Results.Ok(new { status = "ok", scriptVersion = 2 }));
app.MapPost("/rooms", (CreateRoomRequest request, RoomRegistry rooms) => Execute(() => rooms.Create(request with { TrackPresence = true })));
app.MapPost("/rooms/{code}/join", (string code, JoinRoomRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.Join(request with { RoomCode = code, TrackPresence = true })));
app.MapPost("/rooms/{code}/settings", (string code, ConfigureRoomRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.Configure(code, request)));
app.MapPost("/rooms/{code}/ready", (string code, ReadyRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.SetReady(code, request)));
app.MapPost("/rooms/{code}/start", (string code, StartRoomRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.Start(code, request)));
app.MapPost("/rooms/{code}/leave", (string code, LeaveRoomRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.Leave(code, request)));
app.MapPost("/rooms/{code}/rematch", (string code, RematchRequest request, RoomRegistry rooms) =>
    Execute(() => rooms.Rematch(code, request)));
app.MapGet("/rooms/{code}", (string code, RoomRegistry rooms) => Execute(() => rooms.Get(code)));
app.MapGet("/rooms/{code}/snapshot", (string code, RoomRegistry rooms) => Execute(() => rooms.Snapshot(code)));
app.MapGet("/results", (IMatchResultStore results) => Results.Ok(results.List()));
app.MapGet("/results/{id:guid}", (Guid id, IMatchResultStore results) =>
    results.Get(id) is { } result ? Results.Ok(result) : Results.NotFound());

app.Map("/rooms/{code}/stream", async (HttpContext context, string code, RoomRegistry rooms) =>
{
    if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
    string? player = context.Request.Headers["X-Arena-Player"].FirstOrDefault();
    long probe = 0;
    try { rooms.ReadUpdate(code, ref probe, player); }
    catch (KeyNotFoundException) { context.Response.StatusCode = 404; return; }
    using var socket = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext
    {
        KeepAliveInterval = TimeSpan.FromSeconds(1),
        KeepAliveTimeout = TimeSpan.FromSeconds(2)
    });
    // Оставляем операцию чтения активной даже в лобби, чтобы принимать ответы на ping
    // и обнаруживать закрытие сокета.
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
    var close = socket.ReceiveAsync(new ArraySegment<byte>(new byte[128]), stop.Token);
    long revision = 0;
    Guid? connection = null;
    using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
    try
    {
        if (player != null) connection = rooms.Connect(code, player);
        do
        {
            if (close.IsCompleted) break;
            if (rooms.ReadUpdate(code, ref revision, player, connection) is { } update)
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(update);
                await socket.SendAsync(bytes, WebSocketMessageType.Text, true, context.RequestAborted);
                if (update.Result is not null || update.Room.Interruption != null)
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);
                    // Даём клиенту время завершить обмен кадрами закрытия после отправки итога.
                    // Мгновенная отмена чтения может закрыть TCP-соединение до получения последнего снимка.
                    stop.CancelAfter(TimeSpan.FromSeconds(2));
                    await close;
                    break;
                }
            }
        } while (socket.State == WebSocketState.Open && await timer.WaitForNextTickAsync(context.RequestAborted));
    }
    catch (OperationCanceledException) { }
    catch (WebSocketException) { }
    catch (KeyNotFoundException) { }
    finally
    {
        if (connection is { } id) rooms.Disconnect(code, player!, id);
        stop.Cancel();
        try { await close; }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
    }
});

if (lan)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        Console.WriteLine("Сервер запущен. Откройте SnakeArena.exe → «Играть по сети» → «Этот ПК».");
        if (urls.Length > 1)
            Console.WriteLine($"На других компьютерах выберите «Свой адрес» и введите {urls[1]}");
        else
            Console.WriteLine("Для двух игроков на этом компьютере откройте игру дважды.");
        Console.WriteLine("Оставьте это окно открытым. Для остановки сервера нажмите Ctrl+C.");
    });
}
try { app.Run(); }
catch (IOException ex) when (ex.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException)
{
    Console.Error.WriteLine("Адрес уже занят. Если сервер Snake Arena уже запущен, откройте игру и выберите «Этот ПК».");
    Environment.ExitCode = 1;
}
catch (IOException ex)
{
    Console.Error.WriteLine("Не удалось запустить сервер. Проверьте, свободен ли порт и доступна ли сеть.");
    Console.Error.WriteLine(ex.Message);
    Environment.ExitCode = 1;
}

static IResult Execute<T>(Func<T> action)
{
    try { return Results.Ok(action()); }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (UnauthorizedAccessException ex) { return Results.Json(new { error = ex.Message }, statusCode: 403); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}

// Фоновая служба регулярно проверяет активные комнаты. Время следующего хода определяет каждая комната.
public sealed class MatchTicker(RoomRegistry rooms, IMatchResultStore results, ILogger<MatchTicker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(40));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            foreach (var code in rooms.ActiveCodes())
            {
                var snapshot = rooms.Advance(code, respectInterval: true);
                if (snapshot?.IsFinished == true && rooms.Result(code) is { } result)
                {
                    string? warning = null;
                    try { results.Save(result); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        logger.LogError(ex, "Не удалось записать результат {ResultId} комнаты {Code}", result.Id, code);
                        warning = "Итог не сохранён на сервере.";
                    }
                    // Публикуем итог после попытки записи, чтобы клиент сразу получил и предупреждение о возможном сбое.
                    rooms.PublishResult(code, warning);
                }
            }
    }
}
