using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Books;

public sealed class ShelfDocument
{
    public int Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; }
    public List<Book> Books { get; set; } = [];
}

public sealed class Book
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Status { get; set; } = "to-read";
    public int Pages { get; set; }
    public int Page { get; set; }
    public int Sort { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class BookBody
{
    public string? Title { get; set; }
    public string? Author { get; set; }
    public string? Status { get; set; }
    public int Pages { get; set; }
    public int Page { get; set; }
}

public sealed class PageBody
{
    public int? Page { get; set; }
    public int? Step { get; set; }
}

public sealed class ShelfView
{
    public DateTimeOffset UpdatedAt { get; set; }
    public List<BookView> Books { get; set; } = [];
}

public sealed class BookView
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Status { get; set; } = "";
    public string StatusLabel { get; set; } = "";
    public int Pages { get; set; }
    public int Page { get; set; }
    public int? Percent { get; set; }
    public int Sort { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class BookFileException : Exception
{
    public BookFileException(string message, int status = StatusCodes.Status400BadRequest) : base(message)
    {
        Status = status;
    }

    public int Status { get; }
}

public static class BookProgress
{
    public const int MaxPages = 20000;

    public static bool TryStatus(string? value, out string status)
    {
        var text = (value ?? "").Trim().ToLowerInvariant().Replace(' ', '-');
        if (text is "toread") text = "to-read";
        if (text is "want" or "to-read" or "reading" or "done")
        {
            status = text;
            return true;
        }

        status = "";
        return false;
    }

    public static string Label(string status) => status switch
    {
        "want" => "Want",
        "to-read" => "To Read",
        "reading" => "Reading",
        "done" => "Done",
        _ => "To Read"
    };

    public static int Rank(string status) => status switch
    {
        "reading" => 0,
        "to-read" => 1,
        "want" => 2,
        "done" => 3,
        _ => 4
    };

    public static int? Percent(int page, int pages)
    {
        if (pages <= 0) return null;
        if (page <= 0) return 0;
        if (page >= pages) return 100;
        var value = (int)Math.Round(page * 100.0 / pages, MidpointRounding.AwayFromZero);
        if (value < 0) return 0;
        // Stay under 100 until the last page, so 100 means the book is finished.
        if (value > 99) return 99;
        return value;
    }
}

public static class BookJson
{
    public static readonly JsonSerializerOptions Options = Create();

    static JsonSerializerOptions Create()
    {
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
    }
}
