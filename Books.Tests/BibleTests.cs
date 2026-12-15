using System.Text.Json;
using Books;
using Xunit;

namespace Books.Tests;

public sealed class BibleCanonTests
{
    [Fact]
    public void AnUnreadPlanMatchesTheSheet()
    {
        var now = new DateTimeOffset(2026, 12, 14, 18, 0, 0, TimeSpan.Zero);
        var view = BibleCanon.Build(null, TimeZoneInfo.Utc, now);

        Assert.Equal(66, view.BookCount);
        Assert.Equal(39, view.Books.Count(book => book.Testament == "old"));
        Assert.Equal(27, view.Books.Count(book => book.Testament == "new"));
        Assert.Equal(1189, view.Chapters);
        Assert.Equal(1189, view.Remaining);
        Assert.Equal(0, view.Read);
        Assert.Equal(0, view.Percent);
        Assert.Equal(66, view.BooksRemaining);
        Assert.Equal("2027-01-01", view.Start);
        Assert.Equal(4, view.Pace);
        Assert.Null(view.CurrentPace);
        Assert.Equal("", view.CurrentEnd);
        Assert.Equal(new DateOnly(2026, 12, 14).AddDays(BibleCanon.Round(1189 / 4.0)).ToString("yyyy-MM-dd"), view.GoalEnd);

        var song = view.Books.Single(book => book.Id == "song-of-solomon");
        Assert.Equal(8, song.Chapters);
        Assert.Equal("https://biblehub.com/commentaries/songs/1.htm", song.StudyUrl);
        Assert.Contains("Song%20of%20Solomon%201", song.ReadUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void PaceCountsOnlyChaptersReadAfterTheStart()
    {
        var saved = new BibleDocument
        {
            Start = "2026-12-04",
            Pace = 4,
            Books =
            [
                new BibleMark { Id = "genesis", Starting = 5, Current = 25, Notes = true, Study = true }
            ]
        };
        var now = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        var view = BibleCanon.Build(saved, TimeZoneInfo.Utc, now);
        var genesis = view.Books.Single(book => book.Id == "genesis");

        Assert.Equal(50, genesis.Percent);
        Assert.Equal(20, view.Read);
        Assert.Equal(1164, view.Remaining);
        Assert.Equal(2, view.CurrentPace);
        Assert.Equal(1, view.Notes);
        Assert.Equal(1, view.NotesPercent);
        Assert.Equal(1, view.StudyPercent);
        Assert.Equal(new DateOnly(2026, 12, 14).AddDays(582).ToString("yyyy-MM-dd"), view.CurrentEnd);
        Assert.Equal("https://www.biblegateway.com/passage/?search=Genesis%2026", genesis.ReadUrl);
        Assert.Equal("https://biblehub.com/commentaries/genesis/25.htm", genesis.StudyUrl);
    }
}

public sealed class BibleStoreTests : IDisposable
{
    readonly string _dir;
    readonly string _file;
    readonly BookStore _store;

    public BibleStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "books-bible-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "books.json");
        _store = new BookStore(_file);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task SavingABookKeepsTheShelf()
    {
        await _store.AddAsync(Book("Dune", pages: 400, page: 10));
        var view = await _store.SaveBibleBookAsync("genesis", new BibleBookBody
        {
            Starting = 4,
            Current = 80,
            Reads = 2,
            Notes = true,
            Study = false
        }, "UTC", 0);

        var genesis = view.Books.Single(book => book.Id == "genesis");
        Assert.Equal(50, genesis.Current);
        Assert.Equal(4, genesis.Starting);
        Assert.Equal(2, genesis.Reads);
        Assert.Equal(100, genesis.Percent);
        Assert.True(genesis.Notes);
        Assert.False(genesis.Study);
        Assert.Equal(65, view.BooksRemaining);
        Assert.Equal(1, view.NotesPercent);

        var shelf = await _store.ReadAsync();
        var book = Assert.Single(shelf.Books);
        Assert.Equal("Dune", book.Title);
        Assert.Equal(10, book.Page);

        var doc = await ReadDoc();
        Assert.Equal(BibleCanon.DefaultStart, doc.Bible!.Start);
        Assert.Equal(4, doc.Bible.Pace);
        Assert.Single(doc.Log);
        Assert.Equal(50, doc.Bible.Books.Single().Current);
    }

    [Fact]
    public async Task ABadBibleRowIsCorrectedOnLoad()
    {
        var doc = new ShelfDocument
        {
            Version = 2,
            UpdatedAt = DateTimeOffset.UtcNow,
            Bible = new BibleDocument
            {
                Start = "not-a-date",
                Pace = 0,
                Books =
                [
                    new BibleMark { Id = "nope", Current = 3 },
                    new BibleMark { Id = "jonah", Current = 9, Reads = 200 }
                ]
            }
        };
        await File.WriteAllTextAsync(_file, JsonSerializer.Serialize(doc, BookJson.Options));

        var view = await _store.BibleAsync("UTC", 0);
        Assert.Equal("", view.Start);
        Assert.Equal(4, view.Pace);
        var jonah = view.Books.Single(book => book.Id == "jonah");
        Assert.Equal(4, jonah.Current);
        Assert.Equal(99, jonah.Reads);
        Assert.DoesNotContain(view.Books, book => book.Id == "nope");
    }

    [Fact]
    public async Task UnknownBooksAndABlankPaceAreRejected()
    {
        var missing = await Assert.ThrowsAsync<BookFileException>(() =>
            _store.SaveBibleBookAsync("apocrypha", new BibleBookBody(), "UTC", 0));
        Assert.Equal(404, missing.Status);

        var pace = await Assert.ThrowsAsync<BookFileException>(() =>
            _store.SaveBibleSettingsAsync(new BibleSettingsBody { Start = "2027-01-01", Pace = 0 }, "UTC", 0));
        Assert.Equal("Keep the pace between 1 and 100 chapters a day.", pace.Message);
    }

    static BookBody Book(string title, string status = "to-read", int pages = 0, int page = 0) => new()
    {
        Title = title,
        Author = "",
        Status = status,
        Pages = pages,
        Page = page
    };

    async Task<ShelfDocument> ReadDoc()
    {
        var json = await File.ReadAllTextAsync(_file);
        return JsonSerializer.Deserialize<ShelfDocument>(json, BookJson.Options) ?? throw new InvalidOperationException("Missing shelf.");
    }
}
