using System.Globalization;

namespace Books;

public sealed partial class BookStore
{
    public async Task<VocabView> ListVocabAsync(string? on, CancellationToken cancellationToken = default)
    {
        var today = VocabDay(on);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return VocabViewOf(await LoadAsync(cancellationToken), today);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<VocabView> AddVocabAsync(VocabBody body, string? on, CancellationToken cancellationToken = default)
    {
        var today = VocabDay(on);
        return ChangeVocab(vocab =>
        {
            if (vocab.Words.Count >= VocabReview.MaxWords)
                throw new BookFileException("The list is full at 500 words.");

            var entry = new VocabEntry { Id = NewId() };
            ApplyVocab(entry, body, today, creating: true);
            vocab.Words.Add(entry);
        }, today, cancellationToken);
    }

    public Task<VocabView> UpdateVocabAsync(string id, VocabBody body, string? on, CancellationToken cancellationToken = default)
    {
        var today = VocabDay(on);
        return ChangeVocab(vocab =>
        {
            ApplyVocab(FindVocab(vocab, id), body, today, creating: false);
        }, today, cancellationToken);
    }

    public Task<VocabView> DeleteVocabAsync(string id, string? on, CancellationToken cancellationToken = default)
    {
        var today = VocabDay(on);
        return ChangeVocab(vocab =>
        {
            var entry = FindVocab(vocab, id);
            vocab.Words.Remove(entry);
            vocab.Review.RemoveAll(item => item == entry.Id);
        }, today, cancellationToken);
    }

    public async Task<VocabView> DrawVocabAsync(VocabDrawBody? body, CancellationToken cancellationToken = default)
    {
        body ??= new VocabDrawBody();
        var today = VocabDay(body.On);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var doc = await LoadAsync(cancellationToken);
            if (doc.Vocab is null || doc.Vocab.Words is null || doc.Vocab.Words.Count == 0)
                return VocabViewOf(doc, today);

            var vocab = EnsureVocab(doc);
            Func<int, int> next = Random.Shared.Next;
            var plan = VocabReview.Plan(vocab.Words, vocab.Review, vocab.ReviewOn, today, body.Fresh, next);
            if (plan.Changed)
            {
                vocab.Review = plan.Review;
                vocab.ReviewOn = plan.ReviewOn;
                doc.UpdatedAt = DateTimeOffset.UtcNow;
                await WriteCoreAsync(doc, cancellationToken);
            }

            return VocabViewOf(doc, today);
        }
        finally
        {
            _gate.Release();
        }
    }

    async Task<VocabView> ChangeVocab(Action<VocabDocument> change, string today, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var doc = await ReadCoreAsync(cancellationToken);
            Normalize(doc);
            var vocab = EnsureVocab(doc);
            change(vocab);
            Normalize(doc);
            doc.UpdatedAt = DateTimeOffset.UtcNow;
            await WriteCoreAsync(doc, cancellationToken);
            return VocabViewOf(doc, today);
        }
        finally
        {
            _gate.Release();
        }
    }

    static bool NormalizeVocab(ShelfDocument doc)
    {
        if (doc.Vocab is null) return false;
        var vocab = doc.Vocab;
        var changed = false;
        vocab.Words ??= [];
        vocab.Review ??= [];
        if (vocab.ReviewOn is null)
        {
            vocab.ReviewOn = "";
            changed = true;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<VocabEntry>();
        foreach (var entry in vocab.Words)
        {
            if (entry is null)
            {
                changed = true;
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.Id) || !seen.Add(entry.Id))
            {
                entry.Id = NewId();
                seen.Add(entry.Id);
                changed = true;
            }

            if (CleanVocab(entry)) changed = true;
            if (entry.Word.Length == 0)
            {
                changed = true;
                continue;
            }

            kept.Add(entry);
        }

        if (kept.Count != vocab.Words.Count)
        {
            vocab.Words = kept;
            changed = true;
        }

        var ids = kept.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var review = new List<string>();
        var reviewChanged = false;
        foreach (var id in vocab.Review)
        {
            if (string.IsNullOrWhiteSpace(id) || !ids.Contains(id) || review.Contains(id))
            {
                reviewChanged = true;
                continue;
            }

            review.Add(id);
        }

        if (reviewChanged)
        {
            vocab.Review = review;
            changed = true;
        }

        var on = (vocab.ReviewOn ?? "").Trim();
        if (on.Length > 0 && !BibleCanon.TryDate(on, out _)) on = "";
        if (vocab.ReviewOn != on)
        {
            vocab.ReviewOn = on;
            changed = true;
        }

        return changed;
    }

    static bool CleanVocab(VocabEntry entry)
    {
        var changed = false;
        var word = ShelfPlace.Clean(entry.Word);
        if (word.Length > VocabReview.MaxWord) word = word[..VocabReview.MaxWord];
        if (entry.Word != word)
        {
            entry.Word = word;
            changed = true;
        }

        var meaning = ShelfPlace.Clean(entry.Meaning);
        if (meaning.Length > VocabReview.MaxMeaning) meaning = meaning[..VocabReview.MaxMeaning];
        if (entry.Meaning != meaning)
        {
            entry.Meaning = meaning;
            changed = true;
        }

        var confidence = entry.Confidence;
        if (confidence < VocabReview.MinConfidence) confidence = VocabReview.MinConfidence;
        if (confidence > VocabReview.MaxConfidence) confidence = VocabReview.MaxConfidence;
        if (entry.Confidence != confidence)
        {
            entry.Confidence = confidence;
            changed = true;
        }

        var added = (entry.Added ?? "").Trim();
        if (added.Length > 0 && !BibleCanon.TryDate(added, out _)) added = "";
        if (entry.Added != added)
        {
            entry.Added = added;
            changed = true;
        }

        var appeared = (entry.Appeared ?? "").Trim();
        if (appeared.Length > 0 && !BibleCanon.TryDate(appeared, out _)) appeared = "";
        if (entry.Appeared != appeared)
        {
            entry.Appeared = appeared;
            changed = true;
        }

        return changed;
    }

    static void ApplyVocab(VocabEntry entry, VocabBody body, string today, bool creating)
    {
        var word = ShelfPlace.Clean(body.Word);
        if (word.Length == 0) throw new BookFileException("Add a word.");
        if (word.Length > VocabReview.MaxWord) word = word[..VocabReview.MaxWord];

        var meaning = ShelfPlace.Clean(body.Meaning);
        if (meaning.Length > VocabReview.MaxMeaning) meaning = meaning[..VocabReview.MaxMeaning];

        var confidence = body.Confidence == 0 && creating ? VocabReview.MinConfidence : body.Confidence;
        if (confidence < VocabReview.MinConfidence || confidence > VocabReview.MaxConfidence)
            throw new BookFileException("Confidence is a number from 1 to 5.");

        var added = (body.Added ?? "").Trim();
        if (added.Length == 0) added = today;
        if (!BibleCanon.TryDate(added, out _)) throw new BookFileException("Use a real date added.");

        var appeared = creating ? "" : (body.Appeared ?? "").Trim();
        if (appeared.Length > 0 && !BibleCanon.TryDate(appeared, out _))
            throw new BookFileException("Use a real last appeared date, or leave it blank.");

        entry.Word = word;
        entry.Meaning = meaning;
        entry.Confidence = confidence;
        entry.Added = added;
        entry.Appeared = appeared;
    }

    static VocabEntry FindVocab(VocabDocument vocab, string id)
    {
        var entry = vocab.Words.FirstOrDefault(item => item.Id == id);
        if (entry is null) throw new BookFileException("That word was not found.", StatusCodes.Status404NotFound);
        return entry;
    }

    static VocabDocument EnsureVocab(ShelfDocument doc)
    {
        doc.Vocab ??= new VocabDocument();
        doc.Vocab.Words ??= [];
        doc.Vocab.Review ??= [];
        doc.Vocab.ReviewOn ??= "";
        return doc.Vocab;
    }

    static VocabView VocabViewOf(ShelfDocument doc, string today)
    {
        var words = (doc.Vocab?.Words ?? [])
            .OrderByDescending(entry => entry.Added)
            .ThenBy(entry => entry.Word, StringComparer.OrdinalIgnoreCase)
            .Select(VocabEntryViewOf)
            .ToList();
        var byId = words.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        var review = new List<VocabEntryView>();
        foreach (var id in doc.Vocab?.Review ?? [])
        {
            if (byId.TryGetValue(id, out var entry)) review.Add(entry);
        }

        return new VocabView { Today = today, Words = words, Review = review };
    }

    static VocabEntryView VocabEntryViewOf(VocabEntry entry) => new()
    {
        Id = entry.Id,
        Word = entry.Word,
        Meaning = entry.Meaning,
        Added = entry.Added ?? "",
        Appeared = entry.Appeared ?? "",
        Confidence = entry.Confidence
    };

    static string VocabDay(string? on)
    {
        var text = (on ?? "").Trim();
        return BibleCanon.TryDate(text, out _)
            ? text
            : DateTimeOffset.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
