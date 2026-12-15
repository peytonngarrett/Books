using System.Globalization;

namespace Books;

public sealed record BibleBookDef(string Id, string Name, string Testament, int Chapters, string Commentary);

public sealed class BibleDocument
{
    public string Start { get; set; } = "";
    public int Pace { get; set; } = BibleCanon.DefaultPace;
    public List<BibleMark> Books { get; set; } = [];
}

public sealed class BibleMark
{
    public string Id { get; set; } = "";
    public int Starting { get; set; }
    public int Current { get; set; }
    public int Reads { get; set; }
    public bool Notes { get; set; }
    public bool Study { get; set; }
}

public sealed class BibleSettingsBody
{
    public string? Start { get; set; }
    public int Pace { get; set; }
}

public sealed class BibleBookBody
{
    public int Starting { get; set; }
    public int Current { get; set; }
    public int Reads { get; set; }
    public bool Notes { get; set; }
    public bool Study { get; set; }
}

public sealed class BibleView
{
    public string Start { get; set; } = "";
    public int Pace { get; set; }
    public string Today { get; set; } = "";
    public int Chapters { get; set; }
    public int Remaining { get; set; }
    public int Read { get; set; }
    public int BookCount { get; set; }
    public int BooksRemaining { get; set; }
    public int Percent { get; set; }
    public int Notes { get; set; }
    public int NotesPercent { get; set; }
    public int Study { get; set; }
    public int StudyPercent { get; set; }
    public int? CurrentPace { get; set; }
    public string GoalEnd { get; set; } = "";
    public string CurrentEnd { get; set; } = "";
    public List<BibleBookView> Books { get; set; } = [];
}

public sealed class BibleBookView
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Testament { get; set; } = "";
    public int Chapters { get; set; }
    public int Starting { get; set; }
    public int Current { get; set; }
    public int Percent { get; set; }
    public int Reads { get; set; }
    public bool Notes { get; set; }
    public bool Study { get; set; }
    public string ReadUrl { get; set; } = "";
    public string StudyUrl { get; set; } = "";
}

public static class BibleCanon
{
    public const string DefaultStart = "2027-01-01";
    public const int DefaultPace = 4;
    public const int MaxPace = 100;
    public const int MaxReads = 99;

    public static IReadOnlyList<BibleBookDef> Books { get; } =
    [
        Book("genesis", "Genesis", "old", 50),
        Book("exodus", "Exodus", "old", 40),
        Book("leviticus", "Leviticus", "old", 27),
        Book("numbers", "Numbers", "old", 36),
        Book("deuteronomy", "Deuteronomy", "old", 34),
        Book("joshua", "Joshua", "old", 24),
        Book("judges", "Judges", "old", 21),
        Book("ruth", "Ruth", "old", 4),
        Book("1-samuel", "1 Samuel", "old", 31),
        Book("2-samuel", "2 Samuel", "old", 24),
        Book("1-kings", "1 Kings", "old", 22),
        Book("2-kings", "2 Kings", "old", 25),
        Book("1-chronicles", "1 Chronicles", "old", 29),
        Book("2-chronicles", "2 Chronicles", "old", 36),
        Book("ezra", "Ezra", "old", 10),
        Book("nehemiah", "Nehemiah", "old", 13),
        Book("esther", "Esther", "old", 10),
        Book("job", "Job", "old", 42),
        Book("psalms", "Psalms", "old", 150),
        Book("proverbs", "Proverbs", "old", 31),
        Book("ecclesiastes", "Ecclesiastes", "old", 12),
        Book("song-of-solomon", "Song of Solomon", "old", 8, "songs"),
        Book("isaiah", "Isaiah", "old", 66),
        Book("jeremiah", "Jeremiah", "old", 52),
        Book("lamentations", "Lamentations", "old", 5),
        Book("ezekiel", "Ezekiel", "old", 48),
        Book("daniel", "Daniel", "old", 12),
        Book("hosea", "Hosea", "old", 14),
        Book("joel", "Joel", "old", 3),
        Book("amos", "Amos", "old", 9),
        Book("obadiah", "Obadiah", "old", 1),
        Book("jonah", "Jonah", "old", 4),
        Book("micah", "Micah", "old", 7),
        Book("nahum", "Nahum", "old", 3),
        Book("habakkuk", "Habakkuk", "old", 3),
        Book("zephaniah", "Zephaniah", "old", 3),
        Book("haggai", "Haggai", "old", 2),
        Book("zechariah", "Zechariah", "old", 14),
        Book("malachi", "Malachi", "old", 4),
        Book("matthew", "Matthew", "new", 28),
        Book("mark", "Mark", "new", 16),
        Book("luke", "Luke", "new", 24),
        Book("john", "John", "new", 21),
        Book("acts", "Acts", "new", 28),
        Book("romans", "Romans", "new", 16),
        Book("1-corinthians", "1 Corinthians", "new", 16),
        Book("2-corinthians", "2 Corinthians", "new", 13),
        Book("galatians", "Galatians", "new", 6),
        Book("ephesians", "Ephesians", "new", 6),
        Book("philippians", "Philippians", "new", 4),
        Book("colossians", "Colossians", "new", 4),
        Book("1-thessalonians", "1 Thessalonians", "new", 5),
        Book("2-thessalonians", "2 Thessalonians", "new", 3),
        Book("1-timothy", "1 Timothy", "new", 6),
        Book("2-timothy", "2 Timothy", "new", 4),
        Book("titus", "Titus", "new", 3),
        Book("philemon", "Philemon", "new", 1),
        Book("hebrews", "Hebrews", "new", 13),
        Book("james", "James", "new", 5),
        Book("1-peter", "1 Peter", "new", 5),
        Book("2-peter", "2 Peter", "new", 3),
        Book("1-john", "1 John", "new", 5),
        Book("2-john", "2 John", "new", 1),
        Book("3-john", "3 John", "new", 1),
        Book("jude", "Jude", "new", 1),
        Book("revelation", "Revelation", "new", 22)
    ];

    public static BibleBookDef? Find(string? id)
    {
        var key = (id ?? "").Trim();
        return Books.FirstOrDefault(book => book.Id == key);
    }

    public static bool Normalize(BibleDocument bible)
    {
        var changed = false;
        bible.Books ??= [];

        var start = (bible.Start ?? "").Trim();
        if (start.Length > 0 && !TryDate(start, out _)) start = "";
        if (bible.Start != start)
        {
            bible.Start = start;
            changed = true;
        }

        var pace = bible.Pace;
        if (pace < 1) pace = DefaultPace;
        if (pace > MaxPace) pace = MaxPace;
        if (bible.Pace != pace)
        {
            bible.Pace = pace;
            changed = true;
        }

        var next = new List<BibleMark>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mark in bible.Books)
        {
            var def = Find(mark.Id);
            var id = def?.Id ?? "";
            if (def is null || !seen.Add(id))
            {
                changed = true;
                continue;
            }

            var starting = Clamp(mark.Starting, def.Chapters);
            var current = Clamp(mark.Current, def.Chapters);
            var reads = Clamp(mark.Reads, MaxReads);
            if (mark.Id != id || mark.Starting != starting || mark.Current != current || mark.Reads != reads)
            {
                mark.Id = id;
                mark.Starting = starting;
                mark.Current = current;
                mark.Reads = reads;
                changed = true;
            }

            next.Add(mark);
        }

        if (next.Count != bible.Books.Count)
        {
            bible.Books = next;
            changed = true;
        }

        return changed;
    }

    public static BibleView Build(BibleDocument? saved, TimeZoneInfo zone, DateTimeOffset utcNow)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, zone).DateTime);
        var hasPlan = saved is not null;
        var startText = hasPlan ? (saved!.Start ?? "").Trim() : DefaultStart;
        if (startText.Length > 0 && !TryDate(startText, out _)) startText = "";
        var pace = hasPlan ? saved!.Pace : DefaultPace;
        if (pace < 1) pace = DefaultPace;
        if (pace > MaxPace) pace = MaxPace;

        var marks = new Dictionary<string, BibleMark>(StringComparer.Ordinal);
        if (saved is not null)
        {
            foreach (var mark in saved.Books ?? [])
            {
                if (Find(mark.Id) is null) continue;
                marks[mark.Id] = mark;
            }
        }

        var books = new List<BibleBookView>(Books.Count);
        var currentTotal = 0;
        var startingTotal = 0;
        var notes = 0;
        var study = 0;
        var done = 0;
        foreach (var def in Books)
        {
            marks.TryGetValue(def.Id, out var mark);
            var starting = Clamp(mark?.Starting ?? 0, def.Chapters);
            var current = Clamp(mark?.Current ?? 0, def.Chapters);
            var reads = Clamp(mark?.Reads ?? 0, MaxReads);
            var percent = Percent(current, def.Chapters);
            if (percent >= 100) done++;
            if (mark?.Notes == true) notes++;
            if (mark?.Study == true) study++;
            currentTotal += current;
            startingTotal += starting;
            var readChapter = current >= def.Chapters ? 1 : current + 1;
            var studyChapter = current <= 0 ? 1 : Math.Min(current, def.Chapters);
            books.Add(new BibleBookView
            {
                Id = def.Id,
                Name = def.Name,
                Testament = def.Testament,
                Chapters = def.Chapters,
                Starting = starting,
                Current = current,
                Percent = percent,
                Reads = reads,
                Notes = mark?.Notes == true,
                Study = mark?.Study == true,
                ReadUrl = "https://www.biblegateway.com/passage/?search=" + Uri.EscapeDataString(def.Name + " " + readChapter),
                StudyUrl = "https://biblehub.com/commentaries/" + def.Commentary + "/" + studyChapter + ".htm"
            });
        }

        var chapters = books.Sum(book => book.Chapters);
        var remaining = chapters - currentTotal;
        var read = currentTotal - startingTotal;
        TryDate(startText, out var start);
        int? currentPace = null;
        var currentEnd = "";
        if (startText.Length > 0)
        {
            var elapsed = today.DayNumber - start.DayNumber;
            if (elapsed > 0)
            {
                currentPace = Round(read / (double)elapsed);
                if (currentPace > 0) currentEnd = today.AddDays(Round(remaining / (double)currentPace.Value)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }

        var goalEnd = pace > 0
            ? today.AddDays(Round(remaining / (double)pace)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : "";

        return new BibleView
        {
            Start = startText,
            Pace = pace,
            Today = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Chapters = chapters,
            Remaining = remaining,
            Read = read,
            BookCount = books.Count,
            BooksRemaining = books.Count - done,
            Percent = Percent(currentTotal, chapters),
            Notes = notes,
            NotesPercent = Share(notes, books.Count),
            Study = study,
            StudyPercent = Share(study, books.Count),
            CurrentPace = currentPace,
            GoalEnd = goalEnd,
            CurrentEnd = currentEnd,
            Books = books
        };
    }

    public static bool TryDate(string? value, out DateOnly date)
        => DateOnly.TryParseExact((value ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static int Percent(int current, int chapters)
    {
        if (chapters <= 0) return 0;
        return Round(current * 100.0 / chapters);
    }

    public static int Share(int count, int total)
    {
        if (total <= 0) return 0;
        return (int)Math.Floor(count * 100.0 / total);
    }

    public static int Round(double value)
        => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    static int Clamp(int value, int max)
    {
        if (value < 0) return 0;
        if (value > max) return max;
        return value;
    }

    static BibleBookDef Book(string id, string name, string testament, int chapters, string? commentary = null)
        => new(id, name, testament, chapters, commentary ?? id.Replace('-', '_'));
}
