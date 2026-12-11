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
