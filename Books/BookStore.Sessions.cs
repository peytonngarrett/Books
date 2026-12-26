using System.Globalization;

namespace Books;

public sealed partial class BookStore
{
    public const int MaxSessions = 4000;
    public const int MaxSummary = 4000;
    public const int MaxQuote = 1000;
    public const int MaxQuestion = 1000;
    public const int MaxPassage = 200;

    public async Task<SessionView> ListSessionsAsync(string? zone, int? tz, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return SessionViewOf(await LoadAsync(cancellationToken), Clock(zone, tz));
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<SessionView> AddSessionAsync(SessionBody body, string? zone, int? tz, CancellationToken cancellationToken = default)
        => ChangeSessions(doc =>
        {
            doc.Sessions ??= [];
            if (doc.Sessions.Count >= MaxSessions)
                throw new BookFileException("The session log is full.");

            var session = new ReadingSession
            {
                Id = NewId(),
                CreatedAt = DateTimeOffset.UtcNow
            };
            ApplySession(doc, session, body);
            doc.Sessions.Add(session);
            if (session.MarkRead) MarkSessionRead(doc, session);
        }, zone, tz, cancellationToken);

    public Task<SessionView> UpdateSessionAsync(string id, SessionBody body, string? zone, int? tz, CancellationToken cancellationToken = default)
        => ChangeSessions(doc =>
        {
            var session = FindSession(doc, id);
            ApplySession(doc, session, body);
            if (session.MarkRead) MarkSessionRead(doc, session);
        }, zone, tz, cancellationToken);

    public Task<SessionView> DeleteSessionAsync(string id, string? zone, int? tz, CancellationToken cancellationToken = default)
        => ChangeSessions(doc =>
        {
            var session = FindSession(doc, id);
            doc.Sessions.Remove(session);
        }, zone, tz, cancellationToken);

    async Task<SessionView> ChangeSessions(Action<ShelfDocument> change, string? zone, int? tz, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var doc = await ReadCoreAsync(cancellationToken);
            Normalize(doc);
            change(doc);
            Normalize(doc);
            doc.UpdatedAt = DateTimeOffset.UtcNow;
            await WriteCoreAsync(doc, cancellationToken);
            return SessionViewOf(doc, Clock(zone, tz));
        }
        finally
        {
            _gate.Release();
        }
    }

    static void ApplySession(ShelfDocument doc, ReadingSession session, SessionBody body)
    {
        var date = (body.Date ?? "").Trim();
        if (!BibleCanon.TryDate(date, out _))
            throw new BookFileException("Use a real session date.");

        var kind = (body.Kind ?? "").Trim().ToLowerInvariant();
        if (kind is not ("book" or "bible"))
            throw new BookFileException("A session is a book or a Bible passage.");

        var passage = CleanText(body.Passage, MaxPassage);
        var summary = CleanText(body.Summary, MaxSummary);
        var quote = CleanText(body.Quote, MaxQuote);
        var question = CleanText(body.Question, MaxQuestion);
        if (summary.Length == 0)
            throw new BookFileException("Write the 3-sentence summary from memory.");

        var minutes = body.Minutes;
        if (minutes < 1 || minutes > 600)
            throw new BookFileException("Keep the minutes between 1 and 600.");

        var pages = body.Pages;
        if (pages < 0 || pages > 2000)
            throw new BookFileException("Keep the pages between 0 and 2000.");

        var chapter = body.Chapter;
        if (chapter < 0 || chapter > 150)
            throw new BookFileException("Keep the chapter between 0 and 150.");

        session.Date = date;
        session.Kind = kind;
        session.Passage = passage;
        session.Pages = pages;
        session.Chapter = chapter;
        session.Minutes = minutes;
        session.Summary = summary;
        session.Quote = quote;
        session.Question = question;
        session.MarkRead = body.MarkRead;
        session.BookId = "";
        session.BibleBookId = "";

        if (kind == "book")
        {
            var bookId = (body.BookId ?? "").Trim();
            var book = doc.Books.FirstOrDefault(item => item.Id == bookId)
                ?? throw new BookFileException("Pick a book from the shelf.");
            session.BookId = book.Id;
            if (session.Passage.Length == 0) session.Passage = book.Title;
        }
        else
        {
            var bibleId = (body.BibleBookId ?? "").Trim().ToLowerInvariant();
            var def = BibleCanon.Find(bibleId)
                ?? throw new BookFileException("Pick a Bible book.");
            if (chapter > def.Chapters)
                throw new BookFileException("That chapter is past the end of " + def.Name + ".");
            session.BibleBookId = def.Id;
            if (session.Passage.Length == 0)
                session.Passage = chapter > 0 ? def.Name + " " + chapter : def.Name;
        }
    }

    static void MarkSessionRead(ShelfDocument doc, ReadingSession session)
    {
        if (session.Kind != "bible" || session.Chapter <= 0) return;
        var def = BibleCanon.Find(session.BibleBookId);
        if (def is null) return;

        var bible = EnsureBible(doc);
        var mark = bible.Books.FirstOrDefault(item => item.Id == def.Id);
        if (mark is null)
        {
            mark = new BibleMark { Id = def.Id };
            bible.Books.Add(mark);
        }

        if (session.Chapter > mark.Current) mark.Current = session.Chapter;
        mark.Notes = true;
    }

    static ReadingSession FindSession(ShelfDocument doc, string id)
        => (doc.Sessions ?? []).FirstOrDefault(session => session.Id == id)
            ?? throw new BookFileException("That session was not found.", StatusCodes.Status404NotFound);

    static SessionView SessionViewOf(ShelfDocument doc, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var weekEnd = weekStart.AddDays(6);
        var sessions = (doc.Sessions ?? [])
            .OrderByDescending(session => session.Date)
            .ThenByDescending(session => session.CreatedAt)
            .ToList();

        var days = sessions
            .Select(session => session.Date)
            .Where(date => BibleCanon.TryDate(date, out _))
            .Distinct()
            .Select(date =>
            {
                BibleCanon.TryDate(date, out var parsed);
                return parsed;
            })
            .ToHashSet();

        var streakStart = days.Contains(today) ? today : today.AddDays(-1);
        var streak = 0;
        for (var day = streakStart; days.Contains(day); day = day.AddDays(-1)) streak++;

        var week = sessions.Where(session =>
        {
            if (!BibleCanon.TryDate(session.Date, out var date)) return false;
            return date >= weekStart && date <= weekEnd;
        }).ToList();

        var books = (doc.Books ?? []).ToDictionary(book => book.Id, StringComparer.Ordinal);
        return new SessionView
        {
            Today = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Streak = streak,
            PagesThisWeek = week.Sum(session => session.Pages),
            MinutesThisWeek = week.Sum(session => session.Minutes),
            SessionsThisWeek = week.Count,
            Sessions = sessions.Select(session => MapSession(session, books)).ToList(),
            Books = (doc.Books ?? [])
                .OrderBy(book => book.Title, StringComparer.OrdinalIgnoreCase)
                .Select(book => new SessionBookChoice { Id = book.Id, Title = book.Title })
                .ToList(),
            BibleBooks = BibleCanon.Books.Select(book => new SessionBibleChoice
            {
                Id = book.Id,
                Name = book.Name,
                Chapters = book.Chapters
            }).ToList()
        };
    }

    static SessionItemView MapSession(ReadingSession session, Dictionary<string, Book> books)
    {
        var title = session.Passage;
        if (session.Kind == "book" && books.TryGetValue(session.BookId, out var book))
            title = book.Title;
        else if (session.Kind == "bible")
        {
            var def = BibleCanon.Find(session.BibleBookId);
            if (def is not null) title = def.Name;
        }

        return new SessionItemView
        {
            Id = session.Id,
            Date = session.Date,
            Kind = session.Kind,
            BookId = session.BookId,
            BibleBookId = session.BibleBookId,
            Title = title,
            Passage = session.Passage,
            Pages = session.Pages,
            Chapter = session.Chapter,
            Minutes = session.Minutes,
            Summary = session.Summary,
            Quote = session.Quote,
            Question = session.Question,
            MarkRead = session.MarkRead
        };
    }

    static bool NormalizeSessions(ShelfDocument doc)
    {
        var changed = false;
        if (doc.Sessions is null)
        {
            doc.Sessions = [];
            changed = true;
        }

        var bookIds = (doc.Books ?? []).Select(book => book.Id).ToHashSet(StringComparer.Ordinal);
        var kept = new List<ReadingSession>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var session in doc.Sessions)
        {
            if (session is null)
            {
                changed = true;
                continue;
            }

            if (string.IsNullOrWhiteSpace(session.Id) || !seen.Add(session.Id))
            {
                session.Id = NewId();
                seen.Add(session.Id);
                changed = true;
            }

            var date = (session.Date ?? "").Trim();
            if (!BibleCanon.TryDate(date, out _))
            {
                changed = true;
                continue;
            }

            session.Date = date;
            var kind = (session.Kind ?? "").Trim().ToLowerInvariant();
            if (kind is not ("book" or "bible")) kind = "book";
            if (session.Kind != kind)
            {
                session.Kind = kind;
                changed = true;
            }

            session.Passage = CleanText(session.Passage, MaxPassage);
            session.Summary = CleanText(session.Summary, MaxSummary);
            session.Quote = CleanText(session.Quote, MaxQuote);
            session.Question = CleanText(session.Question, MaxQuestion);
            if (session.Minutes < 1) session.Minutes = 1;
            if (session.Minutes > 600) session.Minutes = 600;
            if (session.Pages < 0) session.Pages = 0;
            if (session.Chapter < 0) session.Chapter = 0;
            session.BookId ??= "";
            session.BibleBookId ??= "";

            if (kind == "book" && session.BookId.Length > 0 && !bookIds.Contains(session.BookId))
                session.BookId = "";

            if (session.CreatedAt == default)
            {
                session.CreatedAt = DateTimeOffset.UtcNow;
                changed = true;
            }

            kept.Add(session);
        }

        if (kept.Count != doc.Sessions.Count) changed = true;
        doc.Sessions = kept;
        return changed;
    }

    static string CleanText(string? value, int max)
    {
        var text = (value ?? "").Trim();
        if (text.Length > max) text = text[..max];
        return text;
    }
}
