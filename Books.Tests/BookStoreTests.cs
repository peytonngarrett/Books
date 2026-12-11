using System.Text.Json;
using Books;
using Xunit;

namespace Books.Tests;

public sealed class BookProgressTests
{
    [Theory]
    [InlineData(0, 300, 0)]
    [InlineData(1, 3, 33)]
    [InlineData(2, 3, 67)]
    [InlineData(120, 304, 39)]
    [InlineData(303, 304, 99)]
    [InlineData(300, 300, 100)]
    public void PercentRoundsThePage(int page, int pages, int expected)
    {
        Assert.Equal(expected, BookProgress.Percent(page, pages));
    }

    [Fact]
    public void NoPageCountMeansNoPercent()
    {
        Assert.Null(BookProgress.Percent(0, 0));
    }

    [Theory]
    [InlineData("Want", "want")]
    [InlineData("To Read", "to-read")]
    [InlineData("reading", "reading")]
    [InlineData("DONE", "done")]
    public void StatusNamesNormalize(string raw, string expected)
    {
        Assert.True(BookProgress.TryStatus(raw, out var status));
        Assert.Equal(expected, status);
    }
}

public sealed class BookStoreTests : IDisposable
{
    readonly string _dir;
    readonly string _file;
    readonly BookStore _store;

    public BookStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "books-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "books.json");
        _store = new BookStore(_file);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task FirstReadCreatesAnEmptyShelf()
    {
        var view = await _store.ReadAsync();
        Assert.Empty(view.Books);
        Assert.Contains("\"books\": []", await File.ReadAllTextAsync(_file));
    }

    [Fact]
    public async Task NewBooksLandAtTheTopOfTheirStatus()
    {
        await _store.AddAsync(Book("Older"));
        var shelf = await _store.AddAsync(Book("Newer"));
        Assert.Equal(["Newer", "Older"], shelf.Books.Select(book => book.Title).ToArray());
        Assert.All(shelf.Books, book => Assert.Equal("To Read", book.StatusLabel));
    }

    [Fact]
    public async Task ProgressIsThePageOutOfThePageCount()
    {
        var added = await _store.AddAsync(Book("The Left Hand of Darkness", "reading", pages: 304, page: 120));
        var book = Assert.Single(added.Books);
        Assert.Equal(39, book.Percent);
        Assert.Equal("Reading", book.StatusLabel);

        var moved = await _store.SetPageAsync(book.Id, new PageBody { Page = 152 });
        book = Assert.Single(moved.Books);
        Assert.Equal(152, book.Page);
        Assert.Equal(50, book.Percent);

        var again = await new BookStore(_file).ReadAsync();
        Assert.Equal(152, Assert.Single(again.Books).Page);
    }

    [Fact]
    public async Task SteppingStopsAtTheEnds()
    {
        var added = await _store.AddAsync(Book("Dune", "reading", pages: 2, page: 0));
        var id = Assert.Single(added.Books).Id;

        var down = await _store.SetPageAsync(id, new PageBody { Step = -1 });
        Assert.Equal(0, Assert.Single(down.Books).Page);

        await _store.SetPageAsync(id, new PageBody { Step = 1 });
        await _store.SetPageAsync(id, new PageBody { Step = 1 });
        var up = await _store.SetPageAsync(id, new PageBody { Step = 1 });
        var book = Assert.Single(up.Books);
        Assert.Equal(2, book.Page);
        Assert.Equal(100, book.Percent);
        Assert.Equal("reading", book.Status);
    }

    [Fact]
    public async Task DoneFillsThePageCount()
    {
        var added = await _store.AddAsync(Book("Piranesi", "reading", pages: 245, page: 80));
        var id = Assert.Single(added.Books).Id;
        var done = await _store.UpdateAsync(id, Book("Piranesi", "done", pages: 245, page: 80));
        var book = Assert.Single(done.Books);
        Assert.Equal("done", book.Status);
        Assert.Equal(245, book.Page);
        Assert.Equal(100, book.Percent);
    }

    [Fact]
    public async Task AnEarlierPageMovesAFinishedBookBackToReading()
    {
        var added = await _store.AddAsync(Book("Piranesi", "done", pages: 245, page: 10));
        var finished = Assert.Single(added.Books);
        Assert.Equal(245, finished.Page);

        var reading = await _store.SetPageAsync(finished.Id, new PageBody { Page = 200 });
        var book = Assert.Single(reading.Books);
        Assert.Equal("reading", book.Status);
        Assert.Equal(200, book.Page);
        Assert.Equal(82, book.Percent);
    }

    [Fact]
    public async Task AShorterPageCountKeepsTheCurrentPageInsideTheBook()
    {
        var added = await _store.AddAsync(Book("Dune", "reading", pages: 400, page: 300));
        var id = Assert.Single(added.Books).Id;
        var updated = await _store.UpdateAsync(id, Book("Dune", "reading", pages: 250, page: 300));
        var book = Assert.Single(updated.Books);
        Assert.Equal(250, book.Pages);
        Assert.Equal(250, book.Page);
        Assert.Equal(100, book.Percent);
        Assert.Equal("reading", book.Status);
    }

    [Fact]
    public async Task PageUpdatesWaitForAPageCount()
    {
        var added = await _store.AddAsync(Book("Unknown"));
        var id = Assert.Single(added.Books).Id;
        Assert.Null(Assert.Single(added.Books).Percent);

        var error = await Assert.ThrowsAsync<BookFileException>(() => _store.SetPageAsync(id, new PageBody { Page = 12 }));
        Assert.Equal("Set the page count first.", error.Message);
    }

    [Fact]
    public async Task ABookNeedsATitle()
    {
        var error = await Assert.ThrowsAsync<BookFileException>(() => _store.AddAsync(new BookBody { Title = "  ", Pages = 10 }));
        Assert.Equal("Give the book a title.", error.Message);
    }

    [Fact]
    public async Task DeleteRemovesTheBook()
    {
        var added = await _store.AddAsync(Book("Keep"));
        var other = await _store.AddAsync(Book("Drop"));
        var id = other.Books.Single(book => book.Title == "Drop").Id;
        var left = await _store.DeleteAsync(id);
        Assert.Equal("Keep", Assert.Single(left.Books).Title);
        Assert.NotEmpty(added.Books);
    }

    [Fact]
    public async Task TheShelfGroupsReadingBeforeTheRest()
    {
        await _store.AddAsync(Book("Wanted", "want"));
        await _store.AddAsync(Book("Finished", "done", pages: 10, page: 1));
        await _store.AddAsync(Book("Waiting", "to-read"));
        var shelf = await _store.AddAsync(Book("Open", "reading", pages: 10, page: 1));
        Assert.Equal(["Open", "Waiting", "Wanted", "Finished"], shelf.Books.Select(book => book.Title).ToArray());
        Assert.Equal(100, shelf.Books.Single(book => book.Title == "Finished").Percent);
    }

    static BookBody Book(string title, string status = "to-read", int pages = 0, int page = 0)
        => new()
        {
            Title = title,
            Author = "Ada",
            Status = status,
            Pages = pages,
            Page = page
        };
}

public sealed class ShelfPlaceTests
{
    [Theory]
    [InlineData(false, "", "unorganized")]
    [InlineData(false, "   ", "unorganized")]
    [InlineData(true, "Office", "ereader")]
    [InlineData(false, "Office", "bookcase")]
    public void PlacementKind(bool eReader, string bookcase, string expected)
    {
        Assert.Equal(expected, ShelfPlace.Kind(eReader, bookcase));
    }

    [Fact]
    public void NamesCollapseSpace()
    {
        Assert.Equal("Living Room", ShelfPlace.Clean("  Living   Room "));
    }
}

public sealed class ReadingStatsTests
{
    static readonly TimeZoneInfo Eastern = TimeZoneInfo.CreateCustomTimeZone("books-test-eastern", TimeSpan.FromHours(-5), "Eastern", "Eastern");

    [Fact]
    public void WeekStartsMondayInTheGivenZone()
    {
        var thursday = new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);
        var week = ReadingStats.Week(thursday, Eastern);
        Assert.Equal(new DateTime(2026, 12, 7), TimeZoneInfo.ConvertTime(week.From, Eastern).Date);
        Assert.Equal(new DateTime(2026, 12, 14), TimeZoneInfo.ConvertTime(week.To, Eastern).Date);

        var wednesdayNight = new DateTimeOffset(2026, 12, 10, 3, 30, 0, TimeSpan.Zero);
        var stillThatWeek = ReadingStats.Week(wednesdayNight, Eastern);
        Assert.Equal(new DateTime(2026, 12, 7), TimeZoneInfo.ConvertTime(stillThatWeek.From, Eastern).Date);

        var monday = new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
        var next = ReadingStats.Week(monday, Eastern);
        Assert.Equal(new DateTime(2026, 12, 14), TimeZoneInfo.ConvertTime(next.From, Eastern).Date);
        Assert.Equal("Dec 14 – 20", ReadingStats.WeekLabel(next.From, Eastern));
    }

    [Fact]
    public void MonthFollowsTheLocalCalendar()
    {
        var instant = new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);
        var month = ReadingStats.Month(instant, Eastern);
        Assert.Equal(new DateTime(2026, 12, 1), TimeZoneInfo.ConvertTime(month.From, Eastern).Date);
        Assert.Equal(new DateTime(2027, 1, 1), TimeZoneInfo.ConvertTime(month.To, Eastern).Date);
        Assert.Equal("December 2026", ReadingStats.MonthLabel(month.From, Eastern));
    }

    [Fact]
    public void BaselineDoesNotCountAndForwardDeltasDo()
    {
        var book = "b1";
        var doc = new ShelfDocument
        {
            Books = [new Book { Id = book, Title = "Dune", Author = "Frank", Status = "reading", Pages = 100, Page = 60 }],
            Log =
            [
                new PageMark { BookId = book, At = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), Page = 40, Pages = 100, Status = "reading", Baseline = true },
                new PageMark { BookId = book, At = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero), Page = 55, Pages = 100, Status = "reading" },
                new PageMark { BookId = book, At = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero), Page = 50, Pages = 100, Status = "reading" },
                new PageMark { BookId = book, At = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero), Page = 60, Pages = 100, Status = "done" }
            ]
        };
        var zone = TimeZoneInfo.Utc;
        var stats = ReadingStats.Build(doc, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero), zone);
        Assert.Equal(25, stats.Turned);
        Assert.Equal(1, stats.Finished);
        Assert.Equal(0, stats.Started);
        Assert.Equal(2, stats.ActiveDays);
        var row = Assert.Single(stats.Activity);
        Assert.Equal(25, row.Turned);
        Assert.True(row.Finished);
        Assert.Equal(15, stats.Series.Single(point => point.Label == "Dec 2").Pages);
        Assert.Equal(0, stats.Series.Single(point => point.Label == "Dec 3").Pages);
        Assert.Equal(10, stats.Series.Single(point => point.Label == "Dec 4").Pages);
    }
}

public sealed class ShelfFeatureTests : IDisposable
{
    readonly string _dir;
    readonly string _file;
    readonly BookStore _store;

    public ShelfFeatureTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "books-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "books.json");
        _store = new BookStore(_file);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task ABookCanSitOnAShelf()
    {
        var shelf = await _store.AddAsync(new BookBody
        {
            Title = "Piranesi",
            Author = "Susanna Clarke",
            Status = "reading",
            Pages = 245,
            Page = 10,
            Bookcase = "  Living   Room ",
            Shelf = 0,
            Position = 2
        });
        var book = Assert.Single(shelf.Books);
        Assert.Equal("Living Room", book.Bookcase);
        Assert.Equal(0, book.Shelf);
        Assert.Equal(2, book.Position);
        Assert.Equal("bookcase", book.Place);
        Assert.False(book.EReader);
    }

    [Fact]
    public async Task EReaderClearsTheBookcase()
    {
        var shelf = await _store.AddAsync(new BookBody
        {
            Title = "Kindred",
            EReader = true,
            Bookcase = "Office",
            Shelf = 2,
            Position = 3
        });
        var book = Assert.Single(shelf.Books);
        Assert.True(book.EReader);
        Assert.Equal("", book.Bookcase);
        Assert.Equal(0, book.Shelf);
        Assert.Equal(0, book.Position);
        Assert.Equal("ereader", book.Place);
    }

    [Fact]
    public async Task ABlankBookcaseIsUnorganized()
    {
        var shelf = await _store.AddAsync(new BookBody { Title = "Loose", Shelf = 4, Position = 1 });
        var book = Assert.Single(shelf.Books);
        Assert.Equal("unorganized", book.Place);
        Assert.Equal(0, book.Shelf);
        Assert.Equal(0, book.Position);
    }

    [Fact]
    public async Task CataloguingDoesNotCountAsPagesTurned()
    {
        var added = await _store.AddAsync(new BookBody { Title = "Dune", Author = "Frank", Status = "reading", Pages = 100, Page = 40 });
        var id = Assert.Single(added.Books).Id;
        var around = await StatsAroundNow();
        Assert.Equal(0, around.Turned);

        await _store.SetPageAsync(id, new PageBody { Page = 55 });
        around = await StatsAroundNow();
        Assert.Equal(15, around.Turned);

        await _store.SetPageAsync(id, new PageBody { Page = 50 });
        around = await StatsAroundNow();
        Assert.Equal(15, around.Turned);

        await _store.SetPageAsync(id, new PageBody { Page = 60 });
        around = await StatsAroundNow();
        Assert.Equal(25, around.Turned);
        Assert.Equal(0, around.Finished);

        var done = await _store.UpdateAsync(id, new BookBody { Title = "Dune", Author = "Frank", Status = "done", Pages = 100, Page = 60 });
        Assert.Equal(100, Assert.Single(done.Books).Page);
        around = await StatsAroundNow();
        Assert.Equal(65, around.Turned);
        Assert.Equal(1, around.Finished);
    }

    [Fact]
    public async Task ReadingAgainDoesNotDuplicateTheBaseline()
    {
        await _store.AddAsync(new BookBody { Title = "Dune", Author = "Frank", Pages = 10, Page = 1 });
        var first = await ReadDoc();
        await _store.ReadAsync();
        var second = await ReadDoc();
        Assert.Equal(first.Log.Count, second.Log.Count);
        Assert.True(Assert.Single(second.Log).Baseline);
    }

    [Fact]
    public async Task AnOldShelfGainsABaseline()
    {
        var old = new ShelfDocument
        {
            Version = 1,
            UpdatedAt = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Books =
            [
                new Book
                {
                    Id = "abc",
                    Title = "Old",
                    Author = "A",
                    Status = "reading",
                    Pages = 100,
                    Page = 40,
                    CreatedAt = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero)
                }
            ]
        };
        await File.WriteAllTextAsync(_file, JsonSerializer.Serialize(old, BookJson.Options));
        var view = await _store.ReadAsync();
        Assert.Equal(40, Assert.Single(view.Books).Page);
        var doc = await ReadDoc();
        Assert.Equal(2, doc.Version);
        Assert.True(Assert.Single(doc.Log).Baseline);
        var stats = await _store.StatsAsync("2024-01-01T00:00:00Z", "2024-12-31T00:00:00Z", "UTC", 0);
        Assert.Equal(0, stats.Turned);
    }

    [Fact]
    public async Task TopicsKeepGoalsAndTaggedBooks()
    {
        var seeded = await _store.AddAsync(new BookBody { Title = "Dune", Author = "Frank", Status = "reading", Pages = 100, Page = 10 });
        var id = Assert.Single(seeded.Books).Id;
        var saved = await _store.SaveTopicAsync(null, new TopicBody
        {
            Name = "  History ",
            Goals =
            [
                new GoalBody { Period = "weekly", Pages = 30, Note = "Chapter 1" },
                new GoalBody { Period = "month", Pages = 120 }
            ],
            BookIds = [id]
        });
        var topic = Assert.Single(saved.Topics);
        Assert.Equal("History", topic.Name);
        Assert.Equal(1, topic.Books);
        Assert.Equal(2, topic.Goals.Count);
        Assert.Equal("History", Assert.Single(saved.Books).TopicName);

        await _store.SetPageAsync(id, new PageBody { Page = 25 });
        var study = await _store.StudyAsync("UTC", 0);
        Assert.Equal(15, Assert.Single(study.Week).Turned);
        Assert.Equal(15, Assert.Single(study.Month).Turned);

        var cleared = await _store.DeleteTopicAsync(topic.Id);
        Assert.Empty(cleared.Topics);
        Assert.Equal("", Assert.Single(cleared.Books).TopicId);
    }

    [Fact]
    public async Task CsvImportCreatesUpdatesAndCountsTheAddedDay()
    {
        Assert.Contains("title,author,status,pages,page,bookcase,shelf,position,ereader,topic,added", CsvBooks.Prompt);

        var csv = """
            title,author,status,pages,page,bookcase,shelf,position,ereader,topic,added
            "Dune, Deluxe",Frank Herbert,reading,400,40,Office,0,1,no,History,2026-12-01
            Kindred,Octavia Butler,done,264,10,,,,yes,,
            ,Nobody,reading,10,1,,,,,,
            """;
        var imported = await _store.ImportAsync(csv);
        Assert.Equal(2, imported.Created);
        Assert.Equal(1, imported.Skipped);
        Assert.Contains("Give the book a title.", Assert.Single(imported.Errors));

        var dune = imported.Shelf.Books.Single(book => book.Title == "Dune, Deluxe");
        Assert.Equal("Office", dune.Bookcase);
        Assert.Equal(0, dune.Shelf);
        Assert.Equal(1, dune.Position);
        Assert.Equal("History", dune.TopicName);
        Assert.Equal("bookcase", dune.Place);

        var kindred = imported.Shelf.Books.Single(book => book.Title == "Kindred");
        Assert.True(kindred.EReader);
        Assert.Equal("", kindred.Bookcase);
        Assert.Equal(264, kindred.Page);
        Assert.Equal("done", kindred.Status);

        var day = await _store.StatsAsync("2026-12-01T00:00:00Z", "2026-12-02T00:00:00Z", "UTC", 0);
        Assert.Equal(40, day.Turned);
        Assert.Equal(40, day.Topics.Single(topic => topic.Id == dune.TopicId).Turned);

        var again = await _store.ImportAsync(csv);
        Assert.Equal(0, again.Created);
        Assert.Equal(2, again.Unchanged);
        Assert.Equal(1, again.Skipped);

        var moved = """
            title,author,status,pages,page,bookcase,shelf,position,ereader,topic,added
            "Dune, Deluxe",Frank Herbert,reading,400,50,Office,0,1,no,History,2026-12-01
            """;
        var updated = await _store.ImportAsync(moved);
        Assert.Equal(1, updated.Updated);
        var today = await StatsAroundNow();
        Assert.Equal(10, today.Turned);
        var still = await _store.StatsAsync("2026-12-01T00:00:00Z", "2026-12-02T00:00:00Z", "UTC", 0);
        Assert.Equal(40, still.Turned);
    }

    [Fact]
    public async Task ACsvWithoutATitleColumnIsRejected()
    {
        var error = await Assert.ThrowsAsync<BookFileException>(() => _store.ImportAsync("author\nAda\n"));
        Assert.Equal("The CSV needs a title column.", error.Message);
    }

    async Task<StatsReport> StatsAroundNow()
    {
        var now = DateTimeOffset.UtcNow;
        return await _store.StatsAsync(now.AddHours(-2).ToString("O"), now.AddHours(2).ToString("O"), "UTC", 0);
    }

    async Task<ShelfDocument> ReadDoc()
    {
        var json = await File.ReadAllTextAsync(_file);
        return JsonSerializer.Deserialize<ShelfDocument>(json, BookJson.Options) ?? throw new InvalidOperationException("Missing shelf.");
    }
}
