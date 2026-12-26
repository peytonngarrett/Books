using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Books;

public sealed class ShelfDocument
{
    public int Version { get; set; } = 2;
    public DateTimeOffset UpdatedAt { get; set; }
    public List<Book> Books { get; set; } = [];
    public List<StudyTopic> Topics { get; set; } = [];
    public List<PageMark> Log { get; set; } = [];
    public BibleDocument? Bible { get; set; }
    public VocabDocument? Vocab { get; set; }
    public List<ReadingSession> Sessions { get; set; } = [];
}

public sealed class ReadingSession
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string Kind { get; set; } = "book";
    public string BookId { get; set; } = "";
    public string BibleBookId { get; set; } = "";
    public string Passage { get; set; } = "";
    public int Pages { get; set; }
    public int Chapter { get; set; }
    public int Minutes { get; set; }
    public string Summary { get; set; } = "";
    public string Quote { get; set; } = "";
    public string Question { get; set; } = "";
    public bool MarkRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SessionBody
{
    public string? Date { get; set; }
    public string? Kind { get; set; }
    public string? BookId { get; set; }
    public string? BibleBookId { get; set; }
    public string? Passage { get; set; }
    public int Pages { get; set; }
    public int Chapter { get; set; }
    public int Minutes { get; set; }
    public string? Summary { get; set; }
    public string? Quote { get; set; }
    public string? Question { get; set; }
    public bool MarkRead { get; set; }
}

public sealed class SessionView
{
    public string Today { get; set; } = "";
    public int Streak { get; set; }
    public int PagesThisWeek { get; set; }
    public int MinutesThisWeek { get; set; }
    public int SessionsThisWeek { get; set; }
    public List<SessionItemView> Sessions { get; set; } = [];
    public List<SessionBookChoice> Books { get; set; } = [];
    public List<SessionBibleChoice> BibleBooks { get; set; } = [];
}

public sealed class SessionItemView
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string Kind { get; set; } = "";
    public string BookId { get; set; } = "";
    public string BibleBookId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Passage { get; set; } = "";
    public int Pages { get; set; }
    public int Chapter { get; set; }
    public int Minutes { get; set; }
    public string Summary { get; set; } = "";
    public string Quote { get; set; } = "";
    public string Question { get; set; } = "";
    public bool MarkRead { get; set; }
}

public sealed class SessionBookChoice
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
}

public sealed class SessionBibleChoice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Chapters { get; set; }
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
    public string Bookcase { get; set; } = "";
    public int Shelf { get; set; }
    public int Position { get; set; }
    public bool EReader { get; set; }
    public string TopicId { get; set; } = "";
}

public sealed class StudyTopic
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public List<StudyGoal> Goals { get; set; } = [];
}

public sealed class StudyGoal
{
    public string Id { get; set; } = "";
    public string Period { get; set; } = "week";
    public int Pages { get; set; }
    public string Note { get; set; } = "";
}

/// <summary>
/// A baseline records the page already reached and does not count as pages turned.
/// </summary>
public sealed class PageMark
{
    public string BookId { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public int Page { get; set; }
    public int Pages { get; set; }
    public string Status { get; set; } = "";
    public bool Baseline { get; set; }
}

public sealed class BookBody
{
    public string? Title { get; set; }
    public string? Author { get; set; }
    public string? Status { get; set; }
    public int Pages { get; set; }
    public int Page { get; set; }
    public string? Bookcase { get; set; }
    public int Shelf { get; set; }
    public int Position { get; set; }
    public bool EReader { get; set; }
    public string? TopicId { get; set; }
}

public sealed class PageBody
{
    public int? Page { get; set; }
    public int? Step { get; set; }
}

public sealed class TopicBody
{
    public string? Name { get; set; }
    public List<GoalBody>? Goals { get; set; }
    public List<string>? BookIds { get; set; }
}

public sealed class GoalBody
{
    public string? Id { get; set; }
    public string? Period { get; set; }
    public int Pages { get; set; }
    public string? Note { get; set; }
}

public sealed class ImportBody
{
    public string? Csv { get; set; }
}

public sealed class ShelfView
{
    public DateTimeOffset UpdatedAt { get; set; }
    public List<BookView> Books { get; set; } = [];
    public List<TopicView> Topics { get; set; } = [];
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
    public string Bookcase { get; set; } = "";
    public int Shelf { get; set; }
    public int Position { get; set; }
    public bool EReader { get; set; }
    public string TopicId { get; set; } = "";
    public string TopicName { get; set; } = "";
    public string Place { get; set; } = "";
}

public sealed class TopicView
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public int Books { get; set; }
    public List<GoalView> Goals { get; set; } = [];
}

public sealed class GoalView
{
    public string Id { get; set; } = "";
    public string Period { get; set; } = "";
    public int Pages { get; set; }
    public string Note { get; set; } = "";
}

public sealed class ImportResult
{
    public int Created { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Skipped { get; set; }
    public List<string> Errors { get; set; } = [];
    public ShelfView Shelf { get; set; } = new();
}

public sealed class StatsReport
{
    public int Turned { get; set; }
    public int Finished { get; set; }
    public int Started { get; set; }
    public int ActiveDays { get; set; }
    public int PerActiveDay { get; set; }
    public int Best { get; set; }
    public string BestLabel { get; set; } = "";
    public List<SeriesPoint> Series { get; set; } = [];
    public List<BookActivity> Activity { get; set; } = [];
    public List<TopicPages> Topics { get; set; } = [];
}

public sealed class SeriesPoint
{
    public string Label { get; set; } = "";
    public int Pages { get; set; }
}

public sealed class BookActivity
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int Turned { get; set; }
    public bool Finished { get; set; }
    public bool Started { get; set; }
}

public sealed class TopicPages
{
    public string Id { get; set; } = "";
    public int Turned { get; set; }
}

public sealed class StudyReport
{
    public string WeekLabel { get; set; } = "";
    public string MonthLabel { get; set; } = "";
    public List<TopicPages> Week { get; set; } = [];
    public List<TopicPages> Month { get; set; } = [];
}

public sealed class BookFileException : Exception
{
    public BookFileException(string message, int status = StatusCodes.Status400BadRequest) : base(message)
    {
        Status = status;
    }

    public int Status { get; }
}

public static class ShelfPlace
{
    public const int MaxShelf = 40;
    public const int MaxPosition = 80;
    public const int MaxName = 80;
    public const int MaxGoals = 12;
    public const int MaxGoalPages = 100_000;
    public const int MaxNote = 120;

    public static string Clean(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return "";
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static string Kind(bool eReader, string? bookcase)
    {
        if (eReader) return "ereader";
        if (string.IsNullOrWhiteSpace(bookcase)) return "unorganized";
        return "bookcase";
    }

    public static bool TryPeriod(string? value, out string period)
    {
        var text = (value ?? "").Trim().ToLowerInvariant();
        if (text is "week" or "weekly")
        {
            period = "week";
            return true;
        }

        if (text is "month" or "monthly")
        {
            period = "month";
            return true;
        }

        period = "";
        return false;
    }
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
