namespace Books;

public sealed class VocabDocument
{
    public List<VocabEntry> Words { get; set; } = [];
    public List<string> Review { get; set; } = [];
    public string ReviewOn { get; set; } = "";
}

public sealed class VocabEntry
{
    public string Id { get; set; } = "";
    public string Word { get; set; } = "";
    public string Meaning { get; set; } = "";
    public string Added { get; set; } = "";
    public string Appeared { get; set; } = "";
    public int Confidence { get; set; } = VocabReview.MinConfidence;
}

public sealed class VocabBody
{
    public string? Word { get; set; }
    public string? Meaning { get; set; }
    public string? Added { get; set; }
    public string? Appeared { get; set; }
    public int Confidence { get; set; }
}

public sealed class VocabDrawBody
{
    public string? On { get; set; }
    public bool Fresh { get; set; }
}

public sealed class VocabView
{
    public string Today { get; set; } = "";
    public List<VocabEntryView> Words { get; set; } = [];
    public List<VocabEntryView> Review { get; set; } = [];
}

public sealed class VocabEntryView
{
    public string Id { get; set; } = "";
    public string Word { get; set; } = "";
    public string Meaning { get; set; } = "";
    public string Added { get; set; } = "";
    public string Appeared { get; set; } = "";
    public int Confidence { get; set; }
}

public sealed class VocabPlan
{
    public List<string> Review { get; set; } = [];
    public string ReviewOn { get; set; } = "";
    public bool Changed { get; set; }
}

public static class VocabReview
{
    public const int Show = 3;
    public const int MinConfidence = 1;
    public const int MaxConfidence = 5;
    public const int MaxWord = 80;
    public const int MaxMeaning = 400;
    public const int MaxWords = 500;

    // Confidence 1 is five times as likely as confidence 5.
    public static int Weight(int confidence)
    {
        if (confidence < MinConfidence) confidence = MinConfidence;
        if (confidence > MaxConfidence) confidence = MaxConfidence;
        return MaxConfidence + 1 - confidence;
    }

    public static List<VocabEntry> Sample(IReadOnlyList<VocabEntry> words, int count, Func<int, int> next)
    {
        var picked = new List<VocabEntry>();
        Take(words.ToList(), picked, count, next);
        return picked;
    }

    public static VocabPlan Plan(
        IReadOnlyList<VocabEntry> words,
        IReadOnlyList<string>? review,
        string? reviewOn,
        string today,
        bool fresh,
        Func<int, int> next)
    {
        var byId = new Dictionary<string, VocabEntry>(StringComparer.Ordinal);
        foreach (var word in words)
        {
            if (string.IsNullOrWhiteSpace(word.Id)) continue;
            byId.TryAdd(word.Id, word);
        }

        var kept = new List<VocabEntry>();
        foreach (var id in review ?? [])
        {
            if (string.IsNullOrWhiteSpace(id) || !byId.TryGetValue(id, out var entry)) continue;
            if (kept.Any(item => item.Id == entry.Id)) continue;
            kept.Add(entry);
        }

        var want = Math.Min(Show, byId.Count);
        var on = reviewOn ?? "";
        var sameDay = on == today;
        if (!fresh && sameDay && kept.Count == want)
        {
            var ids = kept.Select(item => item.Id).ToList();
            var same = review is not null && review.Count == ids.Count && review.SequenceEqual(ids);
            return new VocabPlan { Review = ids, ReviewOn = today, Changed = !same };
        }

        var picked = new List<VocabEntry>();
        if (!fresh && sameDay) picked.AddRange(kept);

        var avoid = new HashSet<string>(
            fresh ? kept.Select(item => item.Id) : picked.Select(item => item.Id),
            StringComparer.Ordinal);
        Take(byId.Values.Where(item => !avoid.Contains(item.Id)).ToList(), picked, want, next);
        if (picked.Count < want)
        {
            var have = new HashSet<string>(picked.Select(item => item.Id), StringComparer.Ordinal);
            Take(byId.Values.Where(item => !have.Contains(item.Id)).ToList(), picked, want, next);
        }

        var chosen = picked.Select(item => item.Id).ToList();
        var changed = !sameDay || review is null || review.Count != chosen.Count || !review.SequenceEqual(chosen);
        var stampAll = fresh || !sameDay;
        var keptIds = kept.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in picked)
        {
            if (!stampAll && keptIds.Contains(entry.Id)) continue;
            if (entry.Appeared == today) continue;
            entry.Appeared = today;
            changed = true;
        }

        return new VocabPlan { Review = chosen, ReviewOn = today, Changed = changed };
    }

    static void Take(List<VocabEntry> pool, List<VocabEntry> picked, int want, Func<int, int> next)
    {
        while (picked.Count < want && pool.Count > 0)
        {
            var total = 0;
            foreach (var entry in pool) total += Weight(entry.Confidence);
            if (total <= 0) break;
            var ticket = next(total);
            if (ticket < 0) ticket = 0;
            if (ticket >= total) ticket = total - 1;
            var index = 0;
            for (; index < pool.Count; index++)
            {
                var weight = Weight(pool[index].Confidence);
                if (ticket < weight) break;
                ticket -= weight;
            }

            if (index >= pool.Count) index = pool.Count - 1;
            picked.Add(pool[index]);
            pool.RemoveAt(index);
        }
    }
}
