using System.Text.Json;
using Books;
using Xunit;

namespace Books.Tests;

public sealed class VocabReviewTests
{
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 4)]
    [InlineData(3, 3)]
    [InlineData(4, 2)]
    [InlineData(5, 1)]
    public void HigherConfidenceWeighsLess(int confidence, int weight)
    {
        Assert.Equal(weight, VocabReview.Weight(confidence));
    }

    [Fact]
    public void ANewWordIsPickedMoreOftenThanAFamiliarOne()
    {
        var low = Entry("low", 1);
        var high = Entry("high", 5);
        var random = new Random(1);
        var lowCount = 0;
        for (var i = 0; i < 4000; i++)
        {
            var pick = Assert.Single(VocabReview.Sample([low, high], 1, random.Next));
            if (pick.Id == "low") lowCount++;
        }

        Assert.InRange(lowCount, 3000, 3700);
    }

    [Fact]
    public void AFamiliarWordCanStillBePicked()
    {
        var low = Entry("low", 1);
        var high = Entry("high", 5);
        var pick = Assert.Single(VocabReview.Sample([low, high], 1, _ => 5));
        Assert.Equal("high", pick.Id);
    }

    [Fact]
    public void TheSameDayKeepsTheSameReminder()
    {
        var words = new List<VocabEntry> { Entry("a", 1), Entry("b", 1), Entry("c", 1), Entry("d", 1) };
        var first = VocabReview.Plan(words, [], "", "2026-12-15", false, _ => 0);
        var second = VocabReview.Plan(words, first.Review, first.ReviewOn, "2026-12-15", false, _ => 0);
        Assert.Equal(first.Review, second.Review);
        Assert.False(second.Changed);
        Assert.Equal(3, first.Review.Count);
        Assert.All(words.Where(word => first.Review.Contains(word.Id)), word => Assert.Equal("2026-12-15", word.Appeared));
        Assert.Equal("", words.Single(word => !first.Review.Contains(word.Id)).Appeared);
    }

    [Fact]
    public void NewWordsPreferOnesThatWereNotJustShown()
    {
        var words = new List<VocabEntry> { Entry("a", 5), Entry("b", 5), Entry("c", 5), Entry("d", 1) };
        var first = VocabReview.Plan(words, ["a", "b", "c"], "2026-12-15", "2026-12-15", false, _ => 0);
        Assert.Equal(["a", "b", "c"], first.Review);
        var fresh = VocabReview.Plan(words, first.Review, first.ReviewOn, "2026-12-15", true, _ => 0);
        Assert.Contains("d", fresh.Review);
        Assert.Equal(3, fresh.Review.Count);
    }

    [Fact]
    public void AShortReminderFillsTheGapWithoutRestampingTheRest()
    {
        var words = new List<VocabEntry>
        {
            Entry("a", 1, "2026-01-01"),
            Entry("b", 1, "2026-01-01"),
            Entry("c", 1)
        };
        var plan = VocabReview.Plan(words, ["a", "b"], "2026-12-15", "2026-12-15", false, _ => 0);
        Assert.Equal(["a", "b", "c"], plan.Review);
        Assert.Equal("2026-01-01", words[0].Appeared);
        Assert.Equal("2026-01-01", words[1].Appeared);
        Assert.Equal("2026-12-15", words[2].Appeared);
    }

    static VocabEntry Entry(string id, int confidence, string appeared = "") => new()
    {
        Id = id,
        Word = id,
        Confidence = confidence,
        Appeared = appeared
    };
}

public sealed class VocabStoreTests : IDisposable
{
    readonly string _dir;
    readonly string _file;
    readonly BookStore _store;

    public VocabStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "books-vocab-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "books.json");
        _store = new BookStore(_file);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public async Task AddingAWordKeepsTheShelf()
    {
        await _store.AddAsync(new BookBody { Title = "Dune", Status = "reading", Pages = 400, Page = 10 });
        var added = await _store.AddVocabAsync(Word("ephemeral", "lasting a very short time"), "2026-12-15");
        var entry = Assert.Single(added.Words);
        Assert.Equal("ephemeral", entry.Word);
        Assert.Equal("lasting a very short time", entry.Meaning);
        Assert.Equal("2026-12-15", entry.Added);
        Assert.Equal("", entry.Appeared);
        Assert.Equal(1, entry.Confidence);
        Assert.Empty(added.Review);

        var shelf = await _store.ReadAsync();
        var book = Assert.Single(shelf.Books);
        Assert.Equal("Dune", book.Title);
        var doc = await ReadDoc();
        Assert.NotEmpty(doc.Log);
    }

    [Fact]
    public async Task ConfidenceAndTheOtherFieldsCanChange()
    {
        var added = await _store.AddVocabAsync(Word("laconic", "using few words", 2), "2026-12-15");
        var id = Assert.Single(added.Words).Id;
        var updated = await _store.UpdateVocabAsync(id, new VocabBody
        {
            Word = "laconic",
            Meaning = "using very few words",
            Added = "2026-12-01",
            Appeared = "2026-12-10",
            Confidence = 4
        }, "2026-12-15");
        var entry = Assert.Single(updated.Words);
        Assert.Equal("using very few words", entry.Meaning);
        Assert.Equal("2026-12-01", entry.Added);
        Assert.Equal("2026-12-10", entry.Appeared);
        Assert.Equal(4, entry.Confidence);
    }

    [Fact]
    public async Task ABlankWordIsRejected()
    {
        var error = await Assert.ThrowsAsync<BookFileException>(() => _store.AddVocabAsync(Word("  ", "nope"), "2026-12-15"));
        Assert.Equal("Add a word.", error.Message);
    }

    [Fact]
    public async Task TheReminderStaysPutUntilYouAskForNewWords()
    {
        await _store.AddVocabAsync(Word("alpha", "a"), "2026-12-15");
        await _store.AddVocabAsync(Word("beta", "b"), "2026-12-15");
        await _store.AddVocabAsync(Word("gamma", "c"), "2026-12-15");
        await _store.AddVocabAsync(Word("delta", "d"), "2026-12-15");

        var first = await _store.DrawVocabAsync(new VocabDrawBody { On = "2026-12-15" });
        Assert.Equal(3, first.Review.Count);
        Assert.All(first.Review, entry => Assert.Equal("2026-12-15", entry.Appeared));
        Assert.Contains(first.Words, entry => entry.Appeared == "");

        var again = await _store.DrawVocabAsync(new VocabDrawBody { On = "2026-12-15" });
        Assert.Equal(first.Review.Select(entry => entry.Id), again.Review.Select(entry => entry.Id));

        var hidden = first.Words.Single(entry => first.Review.All(shown => shown.Id != entry.Id));
        var edited = await _store.UpdateVocabAsync(first.Review[0].Id, new VocabBody
        {
            Word = first.Review[0].Word,
            Meaning = first.Review[0].Meaning,
            Added = first.Review[0].Added,
            Appeared = "2026-01-01",
            Confidence = 5
        }, "2026-12-15");
        var kept = edited.Words.Single(entry => entry.Id == first.Review[0].Id);
        Assert.Equal("2026-01-01", kept.Appeared);

        var still = await _store.DrawVocabAsync(new VocabDrawBody { On = "2026-12-15" });
        Assert.Equal("2026-01-01", still.Words.Single(entry => entry.Id == kept.Id).Appeared);

        var fresh = await _store.DrawVocabAsync(new VocabDrawBody { On = "2026-12-15", Fresh = true });
        Assert.Contains(fresh.Review, entry => entry.Id == hidden.Id);

        var nextDay = await _store.DrawVocabAsync(new VocabDrawBody { On = "2026-12-16" });
        Assert.All(nextDay.Review, entry => Assert.Equal("2026-12-16", entry.Appeared));
    }

    [Fact]
    public async Task AMissingVocabListDoesNotRewriteTheShelf()
    {
        await File.WriteAllTextAsync(_file, """
            {
              "version": 2,
              "updatedAt": "2026-12-01T00:00:00+00:00",
              "books": [],
              "topics": [],
              "log": []
            }
            """);
        var view = await _store.ListVocabAsync("2026-12-15");
        Assert.Empty(view.Words);
        var text = await File.ReadAllTextAsync(_file);
        Assert.DoesNotContain("\"vocab\"", text);
    }

    [Fact]
    public async Task AConfidencePastFiveIsPulledBackToFive()
    {
        await File.WriteAllTextAsync(_file, """
            {
              "version": 2,
              "updatedAt": "2026-12-01T00:00:00+00:00",
              "books": [],
              "topics": [],
              "log": [],
              "vocab": {
                "words": [
                  { "id": "a", "word": "zenith", "meaning": "the top", "added": "2026-12-01", "appeared": "", "confidence": 9 },
                  { "id": "b", "word": "   ", "meaning": "", "added": "2026-12-01", "appeared": "", "confidence": 1 }
                ],
                "review": [],
                "reviewOn": ""
              }
            }
            """);
        var view = await _store.ListVocabAsync("2026-12-15");
        var entry = Assert.Single(view.Words);
        Assert.Equal("zenith", entry.Word);
        Assert.Equal(5, entry.Confidence);
    }

    static VocabBody Word(string word, string meaning, int confidence = 1) => new()
    {
        Word = word,
        Meaning = meaning,
        Confidence = confidence
    };

    async Task<ShelfDocument> ReadDoc()
    {
        var json = await File.ReadAllTextAsync(_file);
        return JsonSerializer.Deserialize<ShelfDocument>(json, BookJson.Options) ?? throw new InvalidOperationException("Missing shelf.");
    }
}
