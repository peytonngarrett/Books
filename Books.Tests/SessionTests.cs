using System.Text.Json;
using Books;
using Xunit;

namespace Books.Tests;

public sealed class SessionTests : IDisposable
{
    readonly string _dir;
    readonly string _file;
    readonly BookStore _store;

    public SessionTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "books-sessions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "books.json");
        _store = new BookStore(_file);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task AnOldShelfWithoutSessionsStillLoads()
    {
        await File.WriteAllTextAsync(_file, """
            {
              "version": 2,
              "updatedAt": "2026-12-26T00:00:00Z",
              "books": [],
              "topics": [],
              "log": [],
              "bible": { "start": "2027-01-01", "pace": 4, "books": [] },
              "vocab": { "words": [], "review": [], "reviewOn": "" }
            }
            """);

        var view = await _store.ListSessionsAsync("UTC", 0);
        Assert.Empty(view.Sessions);
        var saved = JsonSerializer.Deserialize<ShelfDocument>(await File.ReadAllTextAsync(_file), BookJson.Options);
        Assert.NotNull(saved);
        Assert.NotNull(saved!.Bible);
        Assert.Equal(4, saved.Bible!.Pace);
        Assert.NotNull(saved.Vocab);
        Assert.Empty(saved.Sessions);
    }

    [Fact]
    public async Task ABibleSessionKeepsTheSummaryAndCanMarkTheChapter()
    {
        await File.WriteAllTextAsync(_file, """
            {
              "version": 2,
              "updatedAt": "2026-12-26T00:00:00Z",
              "books": [],
              "topics": [],
              "log": [],
              "bible": { "start": "2027-01-01", "pace": 4, "books": [] },
              "vocab": { "words": [], "review": [], "reviewOn": "" }
            }
            """);

        var view = await _store.AddSessionAsync(new SessionBody
        {
            Date = "2026-12-28",
            Kind = "bible",
            BibleBookId = "mark",
            Chapter = 1,
            Minutes = 30,
            Summary = "Jesus begins his ministry. He calls disciples and heals.",
            Quote = "The time is fulfilled.",
            Question = "What does it mean to repent?",
            MarkRead = true
        }, "UTC", 0);

        var session = Assert.Single(view.Sessions);
        Assert.Equal("Mark 1", session.Passage);
        Assert.Equal("The time is fulfilled.", session.Quote);

        var bible = await _store.BibleAsync("UTC", 0);
        var mark = Assert.Single(bible.Books, book => book.Id == "mark");
        Assert.Equal(1, mark.Current);
        Assert.True(mark.Notes);

        var saved = JsonSerializer.Deserialize<ShelfDocument>(await File.ReadAllTextAsync(_file), BookJson.Options);
        Assert.NotNull(saved!.Bible);
        Assert.NotNull(saved.Vocab);
        Assert.Single(saved.Sessions);
    }

    [Fact]
    public async Task ABookSessionNeedsAShelfBookAndCountsPagesThisWeek()
    {
        var shelf = await _store.AddAsync(new BookBody
        {
            Title = "Mere Christianity",
            Author = "C. S. Lewis",
            Status = "reading",
            Pages = 227,
            Page = 0
        });
        var book = Assert.Single(shelf.Books);

        var view = await _store.AddSessionAsync(new SessionBody
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
            Kind = "book",
            BookId = book.Id,
            Pages = 10,
            Minutes = 30,
            Summary = "Lewis starts with the law of human nature."
        }, "UTC", 0);

        Assert.Equal(10, view.PagesThisWeek);
        Assert.Equal(1, view.SessionsThisWeek);
        Assert.True(view.Streak >= 1);
        Assert.Equal("Mere Christianity", Assert.Single(view.Sessions).Title);
    }
}
