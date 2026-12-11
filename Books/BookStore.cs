using System.Text;
using System.Text.Json;

namespace Books;

public sealed class BookStore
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
            var doc = await ReadCoreAsync(cancellationToken);
            if (Normalize(doc))
            {
                doc.UpdatedAt = DateTimeOffset.UtcNow;
                await WriteCoreAsync(doc, cancellationToken);
            }

            return ToView(doc);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<ShelfView> AddAsync(BookBody body, CancellationToken cancellationToken = default)
        => Change(doc =>
        {
            var book = new Book
            {
                Id = NewId(),
                CreatedAt = DateTimeOffset.UtcNow
            };
            ApplyBody(book, body);
            book.Sort = TopSort(doc, book.Status, book.Id);
            doc.Books.Add(book);
        }, cancellationToken);

    public Task<ShelfView> UpdateAsync(string id, BookBody body, CancellationToken cancellationToken = default)
        => Change(doc =>
        {
            var book = Find(doc, id);
            var previous = book.Status;
            ApplyBody(book, body);
            if (book.Status != previous) book.Sort = TopSort(doc, book.Status, book.Id);
        }, cancellationToken);

    public Task<ShelfView> SetPageAsync(string id, PageBody body, CancellationToken cancellationToken = default)
        => Change(doc =>
        {
            var book = Find(doc, id);
            if (book.Pages <= 0) throw new BookFileException("Set the page count first.");

            int page;
            if (body.Page is int absolute) page = absolute;
            else if (body.Step is int step) page = book.Page + step;
            else throw new BookFileException("Say which page you are on.");

            if (page < 0) page = 0;
            if (page > book.Pages) page = book.Pages;

            var status = book.Status;
            if (status == "done" && page < book.Pages) status = "reading";
            var statusChanged = status != book.Status;
            book.Page = page;
            book.Status = status;
            if (statusChanged) book.Sort = TopSort(doc, status, book.Id);
        }, cancellationToken);

    public Task<ShelfView> DeleteAsync(string id, CancellationToken cancellationToken = default)
        => Change(doc =>
        {
            var book = Find(doc, id);
            doc.Books.Remove(book);
        }, cancellationToken);

    async Task<ShelfView> Change(Action<ShelfDocument> change, CancellationToken cancellationToken)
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
            return ToView(doc);
        }
        finally
        {
            _gate.Release();
        }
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
        if (doc.Version < 1)
        {
            doc.Version = 1;
            changed = true;
        }

        doc.Books ??= [];
        foreach (var book in doc.Books)
        {
            if (string.IsNullOrWhiteSpace(book.Id))
            {
                book.Id = NewId();
                changed = true;
            }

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

            if (book.CreatedAt == default)
            {
                book.CreatedAt = doc.UpdatedAt == default ? DateTimeOffset.UtcNow : doc.UpdatedAt;
                changed = true;
            }
        }

        return changed;
    }

    static void ApplyBody(Book book, BookBody body)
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

        var pages = body.Pages;
        var page = body.Page;
        if (pages == 0) page = 0;
        else if (page > pages) page = pages;

        book.Title = title;
        book.Author = author;
        book.Status = status;
        book.Pages = pages;
        book.Page = page;
    }

    static Book Find(ShelfDocument doc, string id)
        => doc.Books.FirstOrDefault(book => book.Id == id)
            ?? throw new BookFileException("That book was not found.", StatusCodes.Status404NotFound);

    static int TopSort(ShelfDocument doc, string status, string exceptId)
    {
        var sorts = doc.Books
            .Where(book => book.Id != exceptId && book.Status == status)
            .Select(book => book.Sort);
        return sorts.DefaultIfEmpty(1).Min() - 1;
    }

    static string NewId() => Guid.NewGuid().ToString("N");

    static ShelfView ToView(ShelfDocument doc)
    {
        return new ShelfView
        {
            UpdatedAt = doc.UpdatedAt,
            Books = doc.Books
                .OrderBy(book => BookProgress.Rank(book.Status))
                .ThenBy(book => book.Sort)
                .ThenBy(book => book.Title, StringComparer.OrdinalIgnoreCase)
                .Select(Map)
                .ToList()
        };
    }

    static BookView Map(Book book)
    {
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
            CreatedAt = book.CreatedAt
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
            Version = 1,
            UpdatedAt = DateTimeOffset.UtcNow,
            Books = []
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
