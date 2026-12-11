using System.Globalization;

namespace Books;

public static class ReadingStats
{
    static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    public static int ClampTz(int minutes)
    {
        if (minutes < -14 * 60) return -14 * 60;
        if (minutes > 14 * 60) return 14 * 60;
        return minutes;
    }

    public static TimeZoneInfo Zone(string? zone, int? tzMinutes, DateTimeOffset fallback)
    {
        if (!string.IsNullOrWhiteSpace(zone))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(zone.Trim());
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        var minutes = tzMinutes is int value ? ClampTz(value) : (int)fallback.Offset.TotalMinutes;
        return TimeZoneInfo.CreateCustomTimeZone("books-" + Guid.NewGuid().ToString("N"), TimeSpan.FromMinutes(minutes), "client", "client");
    }

    public static (DateTimeOffset From, DateTimeOffset To) Week(DateTimeOffset utcNow, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(utcNow, zone);
        var back = ((int)local.DayOfWeek + 6) % 7;
        var start = local.Date.AddDays(-back);
        var from = AtMidnight(start, zone);
        return (from, AtMidnight(start.AddDays(7), zone));
    }

    public static (DateTimeOffset From, DateTimeOffset To) Month(DateTimeOffset utcNow, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(utcNow, zone);
        var start = new DateTime(local.Year, local.Month, 1);
        return (AtMidnight(start, zone), AtMidnight(start.AddMonths(1), zone));
    }

    public static string WeekLabel(DateTimeOffset from, TimeZoneInfo zone)
    {
        var start = TimeZoneInfo.ConvertTime(from, zone);
        var end = start.Date.AddDays(6);
        if (start.Year == end.Year && start.Month == end.Month)
            return start.ToString("MMM d", En) + " – " + end.Day.ToString(CultureInfo.InvariantCulture);
        return start.ToString("MMM d", En) + " – " + end.ToString("MMM d", En);
    }

    public static string MonthLabel(DateTimeOffset from, TimeZoneInfo zone)
        => TimeZoneInfo.ConvertTime(from, zone).ToString("MMMM yyyy", En);

    public static StatsReport Build(ShelfDocument doc, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone)
    {
        if (to <= from) to = from.AddDays(1);
        var turned = new Dictionary<string, int>(StringComparer.Ordinal);
        var finished = new HashSet<string>(StringComparer.Ordinal);
        var started = new HashSet<string>(StringComparer.Ordinal);
        var days = new Dictionary<DateTime, int>();

        foreach (var group in (doc.Log ?? []).Where(mark => !string.IsNullOrWhiteSpace(mark.BookId)).GroupBy(mark => mark.BookId))
        {
            var ordered = group.OrderBy(mark => mark.At).ThenBy(mark => mark.Baseline ? 0 : 1).ToList();
            var previousPage = 0;
            var previousStatus = "";
            foreach (var mark in ordered)
            {
                var inRange = mark.At >= from && mark.At < to;
                if (inRange && !mark.Baseline)
                {
                    var delta = Math.Max(0, mark.Page - previousPage);
                    if (delta > 0)
                    {
                        turned[group.Key] = turned.GetValueOrDefault(group.Key) + delta;
                        var day = LocalDate(mark.At, zone);
                        days[day] = days.GetValueOrDefault(day) + delta;
                    }

                    if (mark.Status == "done" && previousStatus != "done") finished.Add(group.Key);
                    if (mark.Status == "reading" && previousStatus != "reading") started.Add(group.Key);
                }

                previousPage = mark.Page;
                previousStatus = mark.Status ?? "";
            }
        }

        var books = doc.Books ?? [];
        var topics = doc.Topics ?? [];
        var activity = new List<BookActivity>();
        foreach (var book in books)
        {
            var pages = turned.GetValueOrDefault(book.Id);
            var didFinish = finished.Contains(book.Id);
            var didStart = started.Contains(book.Id);
            if (pages == 0 && !didFinish && !didStart) continue;
            activity.Add(new BookActivity
            {
                Id = book.Id,
                Title = book.Title,
                Author = book.Author,
                Turned = pages,
                Finished = didFinish,
                Started = didStart
            });
        }

        activity = activity
            .OrderByDescending(item => item.Turned)
            .ThenByDescending(item => item.Finished)
            .ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        DateTime? bestDay = null;
        var best = 0;
        foreach (var pair in days)
        {
            if (bestDay is null || pair.Value > best || (pair.Value == best && pair.Key < bestDay.Value))
            {
                best = pair.Value;
                bestDay = pair.Key;
            }
        }

        var total = activity.Sum(item => item.Turned);
        var active = days.Count;
        return new StatsReport
        {
            Turned = total,
            Finished = activity.Count(item => item.Finished),
            Started = activity.Count(item => item.Started),
            ActiveDays = active,
            PerActiveDay = active == 0 ? 0 : (int)Math.Round(total / (double)active, MidpointRounding.AwayFromZero),
            Best = best,
            BestLabel = bestDay is DateTime bestDate ? bestDate.ToString("MMM d", En) : "",
            Series = Series(from, to, zone, days),
            Activity = activity,
            Topics = topics.Select(topic => new TopicPages
            {
                Id = topic.Id,
                Turned = books.Where(book => book.TopicId == topic.Id).Sum(book => turned.GetValueOrDefault(book.Id))
            }).ToList()
        };
    }

    static List<SeriesPoint> Series(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone, Dictionary<DateTime, int> days)
    {
        var start = LocalDate(from, zone);
        var end = LocalDate(to.AddTicks(-1), zone);
        if (end < start) end = start;
        var span = (end - start).Days + 1;
        List<SeriesPoint> points;
        if (span <= 42) points = ByDay(start, end, days);
        else if (span <= 120) points = ByWeek(start, end, days);
        else if (MonthCount(start, end) <= 24) points = ByMonth(start, end, days);
        else points = Trim(ByYear(start, end, days));
        return points;
    }

    static List<SeriesPoint> ByDay(DateTime start, DateTime end, Dictionary<DateTime, int> days)
    {
        var points = new List<SeriesPoint>();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            points.Add(new SeriesPoint
            {
                Label = day.ToString("MMM d", En),
                Pages = days.GetValueOrDefault(day)
            });
        }

        return points;
    }

    static List<SeriesPoint> ByWeek(DateTime start, DateTime end, Dictionary<DateTime, int> days)
    {
        var cursor = start.AddDays(-((int)start.DayOfWeek + 6) % 7);
        var points = new List<SeriesPoint>();
        while (cursor <= end)
        {
            var next = cursor.AddDays(7);
            var pages = 0;
            for (var day = cursor; day < next; day = day.AddDays(1))
            {
                if (day >= start && day <= end) pages += days.GetValueOrDefault(day);
            }

            var labelDay = cursor < start ? start : cursor;
            points.Add(new SeriesPoint { Label = labelDay.ToString("MMM d", En), Pages = pages });
            cursor = next;
        }

        return points;
    }

    static List<SeriesPoint> ByMonth(DateTime start, DateTime end, Dictionary<DateTime, int> days)
    {
        var cursor = new DateTime(start.Year, start.Month, 1);
        var multiYear = start.Year != end.Year;
        var points = new List<SeriesPoint>();
        while (cursor <= end)
        {
            var next = cursor.AddMonths(1);
            var pages = 0;
            for (var day = cursor < start ? start : cursor; day < next && day <= end; day = day.AddDays(1))
                pages += days.GetValueOrDefault(day);
            points.Add(new SeriesPoint
            {
                Label = cursor.ToString(multiYear ? "MMM yyyy" : "MMM", En),
                Pages = pages
            });
            cursor = next;
        }

        return points;
    }

    static List<SeriesPoint> ByYear(DateTime start, DateTime end, Dictionary<DateTime, int> days)
    {
        var points = new List<SeriesPoint>();
        for (var year = start.Year; year <= end.Year; year++)
        {
            var pages = 0;
            foreach (var pair in days)
            {
                if (pair.Key.Year == year) pages += pair.Value;
            }

            points.Add(new SeriesPoint { Label = year.ToString(CultureInfo.InvariantCulture), Pages = pages });
        }

        return points;
    }

    static List<SeriesPoint> Trim(List<SeriesPoint> points)
    {
        var first = 0;
        var last = points.Count - 1;
        while (first < last && points[first].Pages == 0) first++;
        while (last > first && points[last].Pages == 0) last--;
        if (first == 0 && last == points.Count - 1) return points;
        return points.GetRange(first, last - first + 1);
    }

    static int MonthCount(DateTime start, DateTime end)
        => (end.Year - start.Year) * 12 + end.Month - start.Month + 1;

    static DateTime LocalDate(DateTimeOffset instant, TimeZoneInfo zone)
        => TimeZoneInfo.ConvertTime(instant, zone).Date;

    static DateTimeOffset AtMidnight(DateTime date, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified));
    }
}
