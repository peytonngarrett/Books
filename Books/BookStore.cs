using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Books;

public sealed partial class BookStore
{
    readonly SemaphoreSlim _gate = new(1, 1);

    public BookStore(IConfiguration configuration, IWebHostEnvironment environment)
        : this(Resolve(configuration, environment))
    {
    }

    public BookStore(string filePath)
    {
        FilePath = filePath;
    }

    public string FilePath { get; }

    public async Task<ShelfView> ReadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return ToView(await LoadAsync(cancellationToken));
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<ShelfView> AddAsync(BookBody body, CancellationToken cancellationToken = default)
        => ChangeView(doc =>
        {
            var book = new Book
            {
                Id = NewId(),
                CreatedAt = DateTimeOffset.UtcNow
            };
            ApplyBody(doc, book, body);
            book.Sort = TopSort(doc, book.Status, book.Id);
            doc.Books.Add(book);
            Remember(doc, book, baseline: true, DateTimeOffset.UtcNow);
        }, cancellationToken);

    public Task<ShelfView> UpdateAsync(string id, BookBody body, CancellationToken cancellationToken = default)
        => ChangeView(doc =>
        {
            var book = Find(doc, id);
            var previous = book.Status;
            ApplyBody(doc, book, body);
            if (book.Status != previous) book.Sort = TopSort(doc, book.Status, book.Id);
            Remember(doc, book, baseline: false, DateTimeOffset.UtcNow);
        }, cancellationToken);

    public Task<ShelfView> SetPageAsync(string id, PageBody body, CancellationToken cancellationToken = default)
        => ChangeView(doc =>
        {
            var book = Find(doc, id);
            if (book.Pages <= 0) throw new BookFileException("Set the page count first.");

            int page;
            if (body.Page is int absolute) page = absolute;
            else if (body.Step is int step) page = book.Page + step;
            else throw new BookFileException("Say which page you are on.");

            if (page < 0) page = 0;
            if (page > book.Pages) page = book.Pages;

            var previous = book.Status;
            var status = book.Status;
            if (status == "done" && page < book.Pages) status = "reading";
            book.Page = page;
            book.Status = status;
            NormalizeBook(book);
            if (book.Status != previous) book.Sort = TopSort(doc, book.Status, book.Id);
            Remember(doc, book, baseline: false, DateTimeOffset.UtcNow);
        }, cancellationToken);

    public Task<ShelfView> DeleteAsync(string id, CancellationToken cancellationToken = default)
        => ChangeView(doc =>
        {
            var book = Find(doc, id);
            doc.Books.Remove(book);
            doc.Log.RemoveAll(mark => mark.BookId == book.Id);
        }, cancellationToken);

    public Task<ShelfView> SaveTopicAsync(string? id, TopicBody body, CancellationToken cancellationToken = default)
        => ChangeView(doc =>
        {
            StudyTopic topic;
            if (string.IsNullOrEmpty(id))
            {
                topic = new StudyTopic
                {
                    Id = NewId(),
                    CreatedAt = DateTimeOffset.UtcNow
                };
                doc.Topics.Add(topic);
            }
            else
            {
                topic = doc.Topics.FirstOrDefault(item => item.Id == id)
                    ?? throw new BookFileException("That topic was not found.", StatusCodes.Status404NotFound);
            }

            var name = ShelfPlace.Clean(body.Name);
            if (name.Length == 0) throw new BookFileException("Give the topic a name.");
            if (name.Length > ShelfPlace.MaxName) throw new BookFileException("Keep the topic name under 80 characters.");
            if (doc.Topics.Any(item => item.Id != topic.Id && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new BookFileException("You already have a topic with that name.");
            topic.Name = name;

            var goals = body.Goals ?? [];
            if (goals.Count > ShelfPlace.MaxGoals) throw new BookFileException("Keep a topic to 12 goals.");
            var next = new List<StudyGoal>();
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var goal in goals)
            {
                if (!ShelfPlace.TryPeriod(goal.Period, out var period))
                    throw new BookFileException("Pick a week or a month for each goal.");
                if (goal.Pages < 1) throw new BookFileException("A goal needs at least 1 page.");
                if (goal.Pages > ShelfPlace.MaxGoalPages) throw new BookFileException("Keep a goal under 100,000 pages.");
                var note = (goal.Note ?? "").Trim();
                if (note.Length > ShelfPlace.MaxNote) throw new BookFileException("Keep the note under 120 characters.");
                var goalId = (goal.Id ?? "").Trim();
                if (goalId.Length == 0 || goalId.Length > 40 || !used.Add(goalId)) goalId = NewId();
                next.Add(new StudyGoal
                {
                    Id = goalId,
                    Period = period,
                    Pages = goal.Pages,
                    Note = note
                });
            }

            topic.Goals = next;
            if (body.BookIds is null) return;

            var ids = body.BookIds.Where(value => !string.IsNullOrWhiteSpace(value)).ToHashSet(StringComparer.Ordinal);
            foreach (var book in doc.Books)
            {
                if (ids.Contains(book.Id)) book.TopicId = topic.Id;
                else if (book.TopicId == topic.Id) book.TopicId = "";
            }
        }, cancellationToken);

    public Task<ShelfView> DeleteTopicAsync(string id, CancellationToken cancellationToken = default)
        => ChangeView(doc =>
        {
            var topic = doc.Topics.FirstOrDefault(item => item.Id == id)
                ?? throw new BookFileException("That topic was not found.", StatusCodes.Status404NotFound);
            doc.Topics.Remove(topic);
            foreach (var book in doc.Books)
            {
                if (book.TopicId == topic.Id) book.TopicId = "";
            }
        }, cancellationToken);

    public async Task<ImportResult> ImportAsync(string? csv, CancellationToken cancellationToken = default)
    {
        var parsed = CsvBooks.Parse(csv);
        var (result, view) = await ChangeBoth(doc =>
        {
            var import = new ImportResult();
            import.Errors.AddRange(parsed.Errors);
            import.Skipped = parsed.Errors.Count;
            foreach (var row in parsed.Books)
            {
                StudyTopic? createdTopic = null;
                try
                {
                    var topicId = "";
                    if (row.Topic.Length > 0)
                    {
                        var topic = FindTopic(doc, row.Topic);
                        if (topic is null)
                        {
                            createdTopic = new StudyTopic
                            {
                                Id = NewId(),
                                Name = row.Topic,
                                CreatedAt = DateTimeOffset.UtcNow
                            };
                            doc.Topics.Add(createdTopic);
                            topic = createdTopic;
                        }

                        topicId = topic.Id;
                    }

                    var body = new BookBody
                    {
                        Title = row.Title,
                        Author = row.Author,
                        Status = row.Status,
                        Pages = row.Pages,
                        Page = row.Page,
                        Bookcase = row.Bookcase,
                        Shelf = row.Shelf,
                        Position = row.Position,
                        EReader = row.EReader,
                        TopicId = topicId
                    };
                    var existing = FindMatch(doc, row.Title, row.Author);
                    if (existing is null)
                    {
                        var when = row.Added is DateOnly day ? Noon(day) : DateTimeOffset.UtcNow;
                        var book = new Book
                        {
                            Id = NewId(),
                            CreatedAt = when
                        };
                        ApplyBody(doc, book, body);
                        book.Sort = TopSort(doc, book.Status, book.Id);
                        doc.Books.Add(book);
                        Remember(doc, book, baseline: row.Added is null, when);
                        import.Created++;
                    }
                    else
                    {
                        var before = Signature(existing);
                        var previous = existing.Status;
                        ApplyBody(doc, existing, body);
                        if (existing.Status != previous) existing.Sort = TopSort(doc, existing.Status, existing.Id);
                        if (Signature(existing) == before)
                        {
                            import.Unchanged++;
                        }
                        else
                        {
                            Remember(doc, existing, baseline: false, DateTimeOffset.UtcNow);
                            import.Updated++;
                        }
                    }
                }
                catch (BookFileException ex)
                {
                    if (createdTopic is not null) doc.Topics.Remove(createdTopic);
                    import.Errors.Add("Row " + row.Number + ": " + ex.Message);
                    import.Skipped++;
                }
            }

            if (import.Errors.Count > 40)
            {
                var extra = import.Errors.Count - 40;
                import.Errors = import.Errors.Take(40).ToList();
                import.Errors.Add("And " + extra + " more.");
            }

            return import;
        }, cancellationToken);
        result.Shelf = view;
        return result;
    }

    public async Task<StatsReport> StatsAsync(string? fromText, string? toText, string? zone, int? tz, CancellationToken cancellationToken = default)
    {
        var from = ParseInstant(fromText, "start");
        var to = ParseInstant(toText, "end");
        if (to <= from) to = from.AddDays(1);
        if (to - from > TimeSpan.FromDays(366 * 80))
            throw new BookFileException("Pick a shorter date range.");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var doc = await LoadAsync(cancellationToken);
            return ReadingStats.Build(doc, from, to, ReadingStats.Zone(zone, tz, from));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<StudyReport> StudyAsync(string? zone, int? tz, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var doc = await LoadAsync(cancellationToken);
            var clock = ReadingStats.Zone(zone, tz, DateTimeOffset.UtcNow);
            var now = DateTimeOffset.UtcNow;
            var week = ReadingStats.Week(now, clock);
            var month = ReadingStats.Month(now, clock);
            return new StudyReport
            {
                WeekLabel = ReadingStats.WeekLabel(week.From, clock),
                MonthLabel = ReadingStats.MonthLabel(month.From, clock),
                Week = ReadingStats.Build(doc, week.From, week.To, clock).Topics,
                Month = ReadingStats.Build(doc, month.From, month.To, clock).Topics
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    async Task<ShelfView> ChangeView(Action<ShelfDocument> change, CancellationToken cancellationToken)
    {
        var (_, view) = await ChangeBoth(doc =>
        {
            change(doc);
            return 0;
        }, cancellationToken);
        return view;
    }

    async Task<(T Value, ShelfView View)> ChangeBoth<T>(Func<ShelfDocument, T> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var doc = await ReadCoreAsync(cancellationToken);
            Normalize(doc);
            var value = change(doc);
            Normalize(doc);
            doc.UpdatedAt = DateTimeOffset.UtcNow;
            await WriteCoreAsync(doc, cancellationToken);
            return (value, ToView(doc));
        }
        finally
        {
            _gate.Release();
        }
    }

    async Task<ShelfDocument> LoadAsync(CancellationToken cancellationToken)
    {
        var doc = await ReadCoreAsync(cancellationToken);
        if (Normalize(doc))
        {
            doc.UpdatedAt = DateTimeOffset.UtcNow;
            await WriteCoreAsync(doc, cancellationToken);
        }

        return doc;
    }

    static string Resolve(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configured = configuration["Books:Path"];
        if (string.IsNullOrWhiteSpace(configured)) configured = "data/books.json";
        return Path.IsPathRooted(configured)
            ? configured
            : Path.Combine(environment.ContentRootPath, configured);
    }

    static bool Normalize(ShelfDocument doc)
    {
        var changed = false;
        if (doc.Version < 2)
        {
            doc.Version = 2;
            changed = true;
        }

        doc.Books ??= [];
        doc.Topics ??= [];
        doc.Log ??= [];
        doc.Sessions ??= [];
        if (doc.Bible is not null && BibleCanon.Normalize(doc.Bible)) changed = true;

        foreach (var book in doc.Books)
        {
            if (string.IsNullOrWhiteSpace(book.Id))
            {
                book.Id = NewId();
                changed = true;
            }

            if (NormalizeBook(book)) changed = true;
            if (book.CreatedAt == default)
            {
                book.CreatedAt = doc.UpdatedAt == default ? DateTimeOffset.UtcNow : doc.UpdatedAt;
                changed = true;
            }
        }

        foreach (var topic in doc.Topics)
        {
            if (string.IsNullOrWhiteSpace(topic.Id))
            {
                topic.Id = NewId();
                changed = true;
            }

            var name = ShelfPlace.Clean(topic.Name);
            if (name.Length == 0) name = "Untitled";
            if (name.Length > ShelfPlace.MaxName) name = name[..ShelfPlace.MaxName];
            if (topic.Name != name)
            {
                topic.Name = name;
                changed = true;
            }

            if (topic.CreatedAt == default)
            {
                topic.CreatedAt = doc.UpdatedAt == default ? DateTimeOffset.UtcNow : doc.UpdatedAt;
                changed = true;
            }

            topic.Goals ??= [];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var goal in topic.Goals)
            {
                if (string.IsNullOrWhiteSpace(goal.Id) || !seen.Add(goal.Id))
                {
                    goal.Id = NewId();
                    seen.Add(goal.Id);
                    changed = true;
                }

                if (!ShelfPlace.TryPeriod(goal.Period, out var period)) period = "week";
                if (goal.Period != period)
                {
                    goal.Period = period;
                    changed = true;
                }

                if (goal.Pages < 1)
                {
                    goal.Pages = 1;
                    changed = true;
                }
                else if (goal.Pages > ShelfPlace.MaxGoalPages)
                {
                    goal.Pages = ShelfPlace.MaxGoalPages;
                    changed = true;
                }

                var note = (goal.Note ?? "").Trim();
                if (note.Length > ShelfPlace.MaxNote) note = note[..ShelfPlace.MaxNote];
                if (goal.Note != note)
                {
                    goal.Note = note;
                    changed = true;
                }
            }
        }

        var topicIds = doc.Topics.Select(topic => topic.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var book in doc.Books)
        {
            if (book.TopicId.Length == 0 || topicIds.Contains(book.TopicId)) continue;
            book.TopicId = "";
            changed = true;
        }

        var bookIds = doc.Books.Select(book => book.Id).ToHashSet(StringComparer.Ordinal);
        var removed = doc.Log.RemoveAll(mark => string.IsNullOrWhiteSpace(mark.BookId) || !bookIds.Contains(mark.BookId));
        if (removed > 0) changed = true;
        if (NormalizeVocab(doc)) changed = true;
        if (NormalizeSessions(doc)) changed = true;

        foreach (var book in doc.Books)
        {
            if (doc.Log.Any(mark => mark.BookId == book.Id)) continue;
            Remember(doc, book, baseline: true, book.CreatedAt);
            changed = true;
        }

        return changed;
    }

    static bool NormalizeBook(Book book)
    {
        var changed = false;
        var title = (book.Title ?? "").Trim();
        if (title.Length == 0) title = "Untitled";
        if (book.Title != title)
        {
            book.Title = title;
            changed = true;
        }

        var author = (book.Author ?? "").Trim();
        if (book.Author != author)
        {
            book.Author = author;
            changed = true;
        }

        if (!BookProgress.TryStatus(book.Status, out var status)) status = "to-read";
        if (book.Status != status)
        {
            book.Status = status;
            changed = true;
        }

        if (book.Pages < 0)
        {
            book.Pages = 0;
            changed = true;
        }
        else if (book.Pages > BookProgress.MaxPages)
        {
            book.Pages = BookProgress.MaxPages;
            changed = true;
        }

        if (book.Page < 0)
        {
            book.Page = 0;
            changed = true;
        }

        if (book.Pages == 0 && book.Page != 0)
        {
            book.Page = 0;
            changed = true;
        }
        else if (book.Page > book.Pages)
        {
            book.Page = book.Pages;
            changed = true;
        }

        // A finished book sits on the last page, so the bar matches Done.
        if (book.Status == "done" && book.Pages > 0 && book.Page != book.Pages)
        {
            book.Page = book.Pages;
            changed = true;
        }

        var bookcase = ShelfPlace.Clean(book.Bookcase);
        if (bookcase.Length > ShelfPlace.MaxName) bookcase = bookcase[..ShelfPlace.MaxName];
        if (book.EReader || bookcase.Length == 0)
        {
            if ((book.Bookcase ?? "") != "" || book.Shelf != 0 || book.Position != 0)
            {
                book.Bookcase = "";
                book.Shelf = 0;
                book.Position = 0;
                changed = true;
            }
            else if (book.Bookcase is null)
            {
                book.Bookcase = "";
                changed = true;
            }
        }
        else
        {
            if (book.Bookcase != bookcase)
            {
                book.Bookcase = bookcase;
                changed = true;
            }

            if (book.Shelf < 0 || book.Shelf > ShelfPlace.MaxShelf)
            {
                book.Shelf = Math.Clamp(book.Shelf, 0, ShelfPlace.MaxShelf);
                changed = true;
            }

            if (book.Position < 0 || book.Position > ShelfPlace.MaxPosition)
            {
                book.Position = Math.Clamp(book.Position, 0, ShelfPlace.MaxPosition);
                changed = true;
            }
        }

        var topic = (book.TopicId ?? "").Trim();
        if (book.TopicId != topic)
        {
            book.TopicId = topic;
            changed = true;
        }

        return changed;
    }

    static void ApplyBody(ShelfDocument doc, Book book, BookBody body)
    {
        var title = (body.Title ?? "").Trim();
        if (title.Length == 0) throw new BookFileException("Give the book a title.");
        if (title.Length > 200) throw new BookFileException("Keep the title under 200 characters.");
        var author = (body.Author ?? "").Trim();
        if (author.Length > 200) throw new BookFileException("Keep the author under 200 characters.");

        var rawStatus = (body.Status ?? "").Trim();
        string status;
        if (rawStatus.Length == 0) status = "to-read";
        else if (!BookProgress.TryStatus(rawStatus, out status))
            throw new BookFileException("Pick Want, To Read, Reading, or Done.");

        if (body.Pages < 0) throw new BookFileException("Page count cannot be negative.");
        if (body.Pages > BookProgress.MaxPages) throw new BookFileException("Keep the page count under 20,000.");
        if (body.Page < 0) throw new BookFileException("Page cannot be negative.");

        var bookcase = ShelfPlace.Clean(body.Bookcase);
        if (!body.EReader && bookcase.Length > 0)
        {
            if (bookcase.Length > ShelfPlace.MaxName) throw new BookFileException("Keep the bookcase name under 80 characters.");
            if (body.Shelf < 0 || body.Shelf > ShelfPlace.MaxShelf)
                throw new BookFileException("Shelf numbers start at 0 and stop at 40.");
            if (body.Position < 0 || body.Position > ShelfPlace.MaxPosition)
                throw new BookFileException("Position starts at 0, at the far left, and stops at 80.");
        }

        var topicId = (body.TopicId ?? "").Trim();
        if (topicId.Length > 0 && doc.Topics.All(topic => topic.Id != topicId))
            throw new BookFileException("That study topic was not found.");

        var pages = body.Pages;
        var page = body.Page;
        if (pages == 0) page = 0;
        else if (page > pages) page = pages;

        book.Title = title;
        book.Author = author;
        book.Status = status;
        book.Pages = pages;
        book.Page = page;
        book.EReader = body.EReader;
        book.Bookcase = body.EReader ? "" : bookcase;
        book.Shelf = body.EReader || bookcase.Length == 0 ? 0 : body.Shelf;
        book.Position = body.EReader || bookcase.Length == 0 ? 0 : body.Position;
        book.TopicId = topicId;
        NormalizeBook(book);
    }

    static void Remember(ShelfDocument doc, Book book, bool baseline, DateTimeOffset at)
    {
        doc.Log ??= [];
        var last = doc.Log.LastOrDefault(mark => mark.BookId == book.Id);
        if (last != null && last.Page == book.Page && last.Pages == book.Pages && last.Status == book.Status)
            return;

        doc.Log.Add(new PageMark
        {
            BookId = book.Id,
            At = at,
            Page = book.Page,
            Pages = book.Pages,
            Status = book.Status,
            Baseline = baseline
        });
    }

    static Book Find(ShelfDocument doc, string id)
        => doc.Books.FirstOrDefault(book => book.Id == id)
            ?? throw new BookFileException("That book was not found.", StatusCodes.Status404NotFound);

    static Book? FindMatch(ShelfDocument doc, string title, string author)
    {
        var key = MatchKey(title, author);
        return doc.Books.FirstOrDefault(book => MatchKey(book.Title, book.Author) == key);
    }

    static StudyTopic? FindTopic(ShelfDocument doc, string name)
        => doc.Topics.FirstOrDefault(topic => string.Equals(topic.Name, name, StringComparison.OrdinalIgnoreCase));

    static string MatchKey(string? title, string? author)
        => ShelfPlace.Clean(title).ToLowerInvariant() + "\n" + ShelfPlace.Clean(author).ToLowerInvariant();

    static string Signature(Book book)
        => string.Join('\u001f', book.Title, book.Author, book.Status, book.Pages, book.Page, book.Bookcase, book.Shelf, book.Position, book.EReader, book.TopicId);

    static int TopSort(ShelfDocument doc, string status, string exceptId)
    {
        var sorts = doc.Books
            .Where(book => book.Id != exceptId && book.Status == status)
            .Select(book => book.Sort);
        return sorts.DefaultIfEmpty(1).Min() - 1;
    }

    static string NewId() => Guid.NewGuid().ToString("N");

    static DateTimeOffset Noon(DateOnly day)
        => new(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

    static DateTimeOffset ParseInstant(string? text, string name)
    {
        if (string.IsNullOrWhiteSpace(text) || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
            throw new BookFileException("Pick a " + name + " date.");
        return value;
    }

    static ShelfView ToView(ShelfDocument doc)
    {
        var topics = (doc.Topics ?? [])
            .OrderBy(topic => topic.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var byId = topics.ToDictionary(topic => topic.Id, StringComparer.Ordinal);
        return new ShelfView
        {
            UpdatedAt = doc.UpdatedAt,
            Books = (doc.Books ?? [])
                .OrderBy(book => BookProgress.Rank(book.Status))
                .ThenBy(book => book.Sort)
                .ThenBy(book => book.Title, StringComparer.OrdinalIgnoreCase)
                .Select(book => Map(book, byId))
                .ToList(),
            Topics = topics.Select(topic => new TopicView
            {
                Id = topic.Id,
                Name = topic.Name,
                CreatedAt = topic.CreatedAt,
                Books = (doc.Books ?? []).Count(book => book.TopicId == topic.Id),
                Goals = (topic.Goals ?? []).Select(goal => new GoalView
                {
                    Id = goal.Id,
                    Period = goal.Period,
                    Pages = goal.Pages,
                    Note = goal.Note
                }).ToList()
            }).ToList()
        };
    }

    static BookView Map(Book book, Dictionary<string, StudyTopic> topics)
    {
        topics.TryGetValue(book.TopicId ?? "", out var topic);
        return new BookView
        {
            Id = book.Id,
            Title = book.Title,
            Author = book.Author,
            Status = book.Status,
            StatusLabel = BookProgress.Label(book.Status),
            Pages = book.Pages,
            Page = book.Page,
            Percent = BookProgress.Percent(book.Page, book.Pages),
            Sort = book.Sort,
            CreatedAt = book.CreatedAt,
            Bookcase = book.Bookcase ?? "",
            Shelf = book.Shelf,
            Position = book.Position,
            EReader = book.EReader,
            TopicId = book.TopicId ?? "",
            TopicName = topic?.Name ?? "",
            Place = ShelfPlace.Kind(book.EReader, book.Bookcase)
        };
    }

    async Task<ShelfDocument> ReadCoreAsync(CancellationToken cancellationToken)
    {
        await EnsureAsync(cancellationToken);
        try
        {
            await using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var doc = await JsonSerializer.DeserializeAsync<ShelfDocument>(stream, BookJson.Options, cancellationToken);
            if (doc is null) throw new BookFileException("The shelf file is empty.", StatusCodes.Status500InternalServerError);
            doc.Books ??= [];
            doc.Topics ??= [];
            doc.Log ??= [];
            doc.Sessions ??= [];
            return doc;
        }
        catch (JsonException ex)
        {
            throw new BookFileException("The shelf file could not be read. " + ex.Message, StatusCodes.Status500InternalServerError);
        }
    }

    async Task EnsureAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(FilePath)) return;
        var created = new ShelfDocument
        {
            Version = 2,
            UpdatedAt = DateTimeOffset.UtcNow,
            Books = [],
            Topics = [],
            Log = [],
            Sessions = []
        };
        await WriteCoreAsync(created, cancellationToken);
    }

    async Task WriteCoreAsync(ShelfDocument doc, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temp = FilePath + ".tmp";
        var json = JsonSerializer.Serialize(doc, BookJson.Options);
        await File.WriteAllTextAsync(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);
        File.Move(temp, FilePath, overwrite: true);
    }
}
