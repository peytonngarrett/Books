using Books;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = BookJson.Options.PropertyNamingPolicy;
    options.SerializerOptions.PropertyNameCaseInsensitive = true;
    options.SerializerOptions.WriteIndented = true;
    options.SerializerOptions.DefaultIgnoreCondition = BookJson.Options.DefaultIgnoreCondition;
    options.SerializerOptions.NumberHandling = BookJson.Options.NumberHandling;
    options.SerializerOptions.Encoder = BookJson.Options.Encoder;
});
builder.Services.AddSingleton<BookStore>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler(errors =>
    {
        errors.Run(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { error = "Something went wrong." });
        });
    });
}

var store = app.Services.GetRequiredService<BookStore>();
app.Logger.LogInformation("Shelf file {Path}", store.FilePath);

app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
            context.Response.Headers.CacheControl = "no-store";
        return Task.CompletedTask;
    });
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        var name = context.File.Name;
        if (name is "index.html" or "app.js" or "app.css")
            context.Context.Response.Headers.CacheControl = "no-cache";
    }
});

app.MapGet("/api/books", (BookStore books, CancellationToken cancellationToken) =>
    Work(() => books.ReadAsync(cancellationToken)));

app.MapPost("/api/books", async (BookBody? body, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.AddAsync(body, cancellationToken));
});

app.MapPut("/api/books/{id}", async (string id, BookBody? body, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.UpdateAsync(id, body, cancellationToken));
});

app.MapPost("/api/books/{id}/page", async (string id, PageBody? body, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.SetPageAsync(id, body, cancellationToken));
});

app.MapDelete("/api/books/{id}", async (string id, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    return await Work(() => books.DeleteAsync(id, cancellationToken));
});

app.MapPost("/api/topics", async (TopicBody? body, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.SaveTopicAsync(null, body, cancellationToken));
});

app.MapPut("/api/topics/{id}", async (string id, TopicBody? body, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.SaveTopicAsync(id, body, cancellationToken));
});

app.MapDelete("/api/topics/{id}", async (string id, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    return await Work(() => books.DeleteTopicAsync(id, cancellationToken));
});

app.MapPost("/api/import", async (ImportBody? body, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.ImportAsync(body.Csv, cancellationToken));
});

app.MapGet("/api/import/prompt", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-cache";
    return Results.Text(CsvBooks.Prompt, "text/plain; charset=utf-8");
});

app.MapGet("/api/stats", (string? from, string? to, string? zone, int? tz, BookStore books, CancellationToken cancellationToken) =>
    Work(() => books.StatsAsync(from, to, zone, tz, cancellationToken)));

app.MapGet("/api/study", (string? zone, int? tz, BookStore books, CancellationToken cancellationToken) =>
    Work(() => books.StudyAsync(zone, tz, cancellationToken)));

app.MapGet("/api/bible", (string? zone, int? tz, BookStore books, CancellationToken cancellationToken) =>
    Work(() => books.BibleAsync(zone, tz, cancellationToken)));

app.MapPut("/api/bible", async (BibleSettingsBody? body, string? zone, int? tz, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.SaveBibleSettingsAsync(body, zone, tz, cancellationToken));
});

app.MapPut("/api/bible/{id}", async (string id, BibleBookBody? body, string? zone, int? tz, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.SaveBibleBookAsync(id, body, zone, tz, cancellationToken));
});

app.MapGet("/api/sessions", (string? zone, int? tz, BookStore books, CancellationToken cancellationToken) =>
    Work(() => books.ListSessionsAsync(zone, tz, cancellationToken)));

app.MapPost("/api/sessions", async (SessionBody? body, string? zone, int? tz, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.AddSessionAsync(body, zone, tz, cancellationToken));
});

app.MapPut("/api/sessions/{id}", async (string id, SessionBody? body, string? zone, int? tz, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.UpdateSessionAsync(id, body, zone, tz, cancellationToken));
});

app.MapDelete("/api/sessions/{id}", async (string id, string? zone, int? tz, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    return await Work(() => books.DeleteSessionAsync(id, zone, tz, cancellationToken));
});

app.MapGet("/api/vocab", (string? on, BookStore books, CancellationToken cancellationToken) =>
    Work(() => books.ListVocabAsync(on, cancellationToken)));

app.MapPost("/api/vocab", async (VocabBody? body, string? on, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.AddVocabAsync(body, on, cancellationToken));
});

app.MapPost("/api/vocab/draw", async (VocabDrawBody? body, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    return await Work(() => books.DrawVocabAsync(body, cancellationToken));
});

app.MapPut("/api/vocab/{id}", async (string id, VocabBody? body, string? on, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    if (body is null) return EmptyBody();
    return await Work(() => books.UpdateVocabAsync(id, body, on, cancellationToken));
});

app.MapDelete("/api/vocab/{id}", async (string id, string? on, BookStore books, HttpRequest request, CancellationToken cancellationToken) =>
{
    if (!SameOrigin(request)) return Forbidden();
    return await Work(() => books.DeleteVocabAsync(id, on, cancellationToken));
});

app.MapFallbackToFile("index.html");
app.Run();

static async Task<IResult> Work<T>(Func<Task<T>> action)
{
    try
    {
        return Results.Json(await action(), BookJson.Options);
    }
    catch (BookFileException ex)
    {
        return Results.Json(new { error = ex.Message }, BookJson.Options, statusCode: ex.Status);
    }
}

static IResult EmptyBody()
    => Results.Json(new { error = "The request was empty." }, BookJson.Options, statusCode: StatusCodes.Status400BadRequest);

static IResult Forbidden()
    => Results.Json(new { error = "Open Books on this server to save." }, BookJson.Options, statusCode: StatusCodes.Status403Forbidden);

static bool SameOrigin(HttpRequest request)
{
    if (!request.Headers.TryGetValue("Origin", out var origin) || string.IsNullOrWhiteSpace(origin))
        return true;
    if (!Uri.TryCreate(origin.ToString(), UriKind.Absolute, out var uri))
        return false;
    return string.Equals(uri.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase);
}
