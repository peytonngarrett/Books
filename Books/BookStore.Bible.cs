namespace Books;

public sealed partial class BookStore
{
    public async Task<BibleView> BibleAsync(string? zone, int? tz, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var doc = await LoadAsync(cancellationToken);
            return BibleCanon.Build(doc.Bible, Clock(zone, tz), DateTimeOffset.UtcNow);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<BibleView> SaveBibleSettingsAsync(BibleSettingsBody body, string? zone, int? tz, CancellationToken cancellationToken = default)
        => ChangeBible(doc =>
        {
            var start = (body.Start ?? "").Trim();
            if (start.Length > 0 && !BibleCanon.TryDate(start, out _))
                throw new BookFileException("Use a real start date.");
            if (body.Pace < 1 || body.Pace > BibleCanon.MaxPace)
                throw new BookFileException("Keep the pace between 1 and 100 chapters a day.");

            var bible = EnsureBible(doc);
            bible.Start = start;
            bible.Pace = body.Pace;
        }, zone, tz, cancellationToken);

    public Task<BibleView> SaveBibleBookAsync(string id, BibleBookBody body, string? zone, int? tz, CancellationToken cancellationToken = default)
        => ChangeBible(doc =>
        {
            var def = BibleCanon.Find(id) ?? throw new BookFileException("That book is not in this list.", StatusCodes.Status404NotFound);
            var bible = EnsureBible(doc);
            var mark = bible.Books.FirstOrDefault(item => item.Id == def.Id);
            if (mark is null)
            {
                mark = new BibleMark { Id = def.Id };
                bible.Books.Add(mark);
            }

            mark.Starting = body.Starting;
            mark.Current = body.Current;
            mark.Reads = body.Reads;
            mark.Notes = body.Notes;
            mark.Study = body.Study;
        }, zone, tz, cancellationToken);

    async Task<BibleView> ChangeBible(Action<ShelfDocument> change, string? zone, int? tz, CancellationToken cancellationToken)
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
            return BibleCanon.Build(doc.Bible, Clock(zone, tz), DateTimeOffset.UtcNow);
        }
        finally
        {
            _gate.Release();
        }
    }

    static BibleDocument EnsureBible(ShelfDocument doc)
    {
        doc.Bible ??= new BibleDocument
        {
            Start = BibleCanon.DefaultStart,
            Pace = BibleCanon.DefaultPace
        };
        doc.Bible.Books ??= [];
        return doc.Bible;
    }

    static TimeZoneInfo Clock(string? zone, int? tz)
        => ReadingStats.Zone(zone, tz, DateTimeOffset.UtcNow);
}
