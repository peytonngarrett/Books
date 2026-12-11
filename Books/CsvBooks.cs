using System.Globalization;
using System.Text;

namespace Books;

public sealed class CsvBook
{
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Status { get; set; } = "to-read";
    public int Pages { get; set; }
    public int Page { get; set; }
    public string Bookcase { get; set; } = "";
    public int Shelf { get; set; }
    public int Position { get; set; }
    public bool EReader { get; set; }
    public string Topic { get; set; } = "";
    public DateOnly? Added { get; set; }
}

public sealed class CsvParse
{
    public List<CsvBook> Books { get; set; } = [];
    public List<string> Errors { get; set; } = [];
}

public static class CsvBooks
{
    public const int MaxChars = 1_500_000;
    public const int MaxRows = 5000;

    public const string Prompt = """
        You are writing a CSV file I can import into my Books app. Reply with the CSV only. Use this header row exactly:

        title,author,status,pages,page,bookcase,shelf,position,ereader,topic,added

        Column rules:
        - title: the book title. Required.
        - author: the author. Leave it blank if unknown. Keep it the same when you mean a book already on the shelf, because title plus author is how a row updates a book.
        - status: one of want, to-read, reading, done.
        - pages: how many pages the book has. Use 0 if unknown.
        - page: the page I am on. Use 0 if I have not started. If status is done, set page equal to pages.
        - bookcase: the bookcase name, such as Living Room. Leave it blank if the book is not on a bookcase.
        - shelf: the shelf number. 0 is the top shelf. Leave it blank if there is no bookcase.
        - position: the spot on that shelf. 0 is the far left. Leave it blank if there is no bookcase.
        - ereader: yes if the book lives on an e-reader, otherwise no. An e-reader book is not placed on a bookcase.
        - topic: the self-study topic this book belongs to, or blank. Spell a topic the same way on every row.
        - added: the day I reached the current page, as YYYY-MM-DD. Those pages count toward progress on that day. Leave it blank if this row should not be added to the progress chart. This date is used when the book is new.

        A book with a blank bookcase and ereader no is Unorganized.
        The shelf viewer shows bookcases first, then E-Reader, then Unorganized.
        Quote a field that contains a comma or a quote. One book per row. UTF-8.

        Example:
        The Left Hand of Darkness,Ursula K. Le Guin,reading,304,120,Living Room,0,0,no,,2026-12-01
        "Dune, Deluxe",Frank Herbert,done,412,412,,,,no,,
        """;

    static readonly Dictionary<string, string> Headers = new(StringComparer.Ordinal)
    {
        ["title"] = "title",
        ["author"] = "author",
        ["status"] = "status",
        ["pages"] = "pages",
        ["pagecount"] = "pages",
        ["page"] = "page",
        ["currentpage"] = "page",
        ["bookcase"] = "bookcase",
        ["shelf"] = "shelf",
        ["position"] = "position",
        ["ereader"] = "ereader",
        ["ebook"] = "ereader",
        ["topic"] = "topic",
        ["study"] = "topic",
        ["added"] = "added",
        ["date"] = "added"
    };

    public static CsvParse Parse(string? csv)
    {
        var text = (csv ?? "").TrimStart('\uFEFF');
        if (text.Trim().Length == 0) throw new BookFileException("Paste a CSV or choose a file.");
        if (text.Length > MaxChars) throw new BookFileException("Keep the CSV under 1.5 MB.");

        var records = Records(text);
        var headerIndex = -1;
        for (var i = 0; i < records.Count; i++)
        {
            if (records[i].All(field => field.Trim().Length == 0)) continue;
            headerIndex = i;
            break;
        }

        if (headerIndex < 0) throw new BookFileException("The CSV has no books.");

        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < records[headerIndex].Count; i++)
        {
            var key = HeaderKey(records[headerIndex][i]);
            if (!Headers.TryGetValue(key, out var name)) continue;
            if (!columns.ContainsKey(name)) columns[name] = i;
        }

        if (!columns.ContainsKey("title")) throw new BookFileException("The CSV needs a title column.");

        var result = new CsvParse();
        var dataRows = 0;
        for (var r = headerIndex + 1; r < records.Count; r++)
        {
            var fields = records[r];
            if (fields.All(field => field.Trim().Length == 0)) continue;
            dataRows++;
            if (dataRows > MaxRows)
                throw new BookFileException("Keep an import to 5,000 books.");

            var number = r + 1;
            try
            {
                result.Books.Add(ReadRow(number, fields, columns));
            }
            catch (BookFileException ex)
            {
                result.Errors.Add("Row " + number + ": " + ex.Message);
            }
        }

        if (dataRows == 0) throw new BookFileException("The CSV has no books.");
        return result;
    }

    static CsvBook ReadRow(int number, List<string> fields, Dictionary<string, int> columns)
    {
        var title = Field(fields, columns, "title").Trim();
        if (title.Length == 0) throw new BookFileException("Give the book a title.");
        if (title.Length > 200) throw new BookFileException("Keep the title under 200 characters.");

        var author = Field(fields, columns, "author").Trim();
        if (author.Length > 200) throw new BookFileException("Keep the author under 200 characters.");

        var statusText = Field(fields, columns, "status").Trim();
        var status = "to-read";
        if (statusText.Length > 0 && !BookProgress.TryStatus(statusText, out status))
            throw new BookFileException("Status must be want, to-read, reading, or done.");

        var pages = IntField(fields, columns, "pages", 0);
        var page = IntField(fields, columns, "page", 0);
        if (pages < 0 || page < 0) throw new BookFileException("Page numbers cannot be negative.");
        if (pages > BookProgress.MaxPages || page > BookProgress.MaxPages)
            throw new BookFileException("Keep page numbers under 20,000.");

        var bookcase = ShelfPlace.Clean(Field(fields, columns, "bookcase"));
        if (bookcase.Length > ShelfPlace.MaxName) throw new BookFileException("Keep the bookcase name under 80 characters.");

        var shelf = IntField(fields, columns, "shelf", 0);
        var position = IntField(fields, columns, "position", 0);
        if (shelf < 0 || shelf > ShelfPlace.MaxShelf) throw new BookFileException("Shelf numbers start at 0 and stop at 40.");
        if (position < 0 || position > ShelfPlace.MaxPosition) throw new BookFileException("Position starts at 0, at the far left, and stops at 80.");

        var topic = ShelfPlace.Clean(Field(fields, columns, "topic"));
        if (topic.Length > ShelfPlace.MaxName) throw new BookFileException("Keep the topic name under 80 characters.");

        return new CsvBook
        {
            Number = number,
            Title = title,
            Author = author,
            Status = status,
            Pages = pages,
            Page = page,
            Bookcase = bookcase,
            Shelf = shelf,
            Position = position,
            EReader = BoolField(fields, columns, "ereader"),
            Topic = topic,
            Added = DateField(fields, columns, "added")
        };
    }

    static string Field(List<string> fields, Dictionary<string, int> columns, string name)
    {
        if (!columns.TryGetValue(name, out var index) || index < 0 || index >= fields.Count) return "";
        return fields[index];
    }

    static int IntField(List<string> fields, Dictionary<string, int> columns, string name, int fallback)
    {
        var text = Field(fields, columns, name).Trim();
        if (text.Length == 0) return fallback;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new BookFileException(char.ToUpperInvariant(name[0]) + name[1..] + " should be a whole number.");
        return value;
    }

    static bool BoolField(List<string> fields, Dictionary<string, int> columns, string name)
    {
        var text = Field(fields, columns, name).Trim().ToLowerInvariant();
        if (text is "" or "no" or "n" or "false" or "0") return false;
        if (text is "yes" or "y" or "true" or "1") return true;
        throw new BookFileException("E-reader should be yes or no.");
    }

    static DateOnly? DateField(List<string> fields, Dictionary<string, int> columns, string name)
    {
        var text = Field(fields, columns, name).Trim();
        if (text.Length == 0) return null;
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return day;
        if (text.Length >= 10 && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
            return day;
        throw new BookFileException("Use YYYY-MM-DD for added.");
    }

    static string HeaderKey(string value)
    {
        var chars = value.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray();
        return new string(chars);
    }

    static List<List<string>> Records(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else quotes = false;
                }
                else field.Append(c);
            }
            else if (c == '"') quotes = true;
            else if (c == ',')
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = [];
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            }
            else field.Append(c);
        }

        if (quotes) throw new BookFileException("A quote in the CSV was not closed.");
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }
}
