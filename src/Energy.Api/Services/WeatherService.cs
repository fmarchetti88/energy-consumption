using System.Globalization;
using System.Text.Json;
using Energy.Api.Data;
using Energy.Api.Domain;

namespace Energy.Api.Services;

/// <summary>Ora locale della casa (il server su Render gira in UTC).</summary>
public sealed class Clock
{
    private static readonly TimeZoneInfo Rome = LoadRome();
    public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Rome);
    public DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>Usa il database dei fusi del sistema; se manca (immagini minimali) applica le regole CET/CEST.</summary>
    private static TimeZoneInfo LoadRome()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Rome"); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday));
            return TimeZoneInfo.CreateCustomTimeZone("Europe/Rome", TimeSpan.FromHours(1), "Europe/Rome", "CET", "CEST", [rule]);
        }
    }
}

/// <summary>
/// Temperature da Open-Meteo (gratuito, senza chiave). I dati orari vengono aggregati per giorno.
/// API "forecast" per gli ultimi 92 giorni + 7 di previsione, API "archive" per le date più vecchie.
/// </summary>
public sealed class WeatherService(
    HttpClient http,
    WeatherRepository repo,
    Clock clock,
    ILogger<WeatherService> logger)
{
    private const int RecentDays = 92;
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(3);
    private static readonly SemaphoreSlim Lock = new(1, 1);
    private static DateTime _lastRecentRefreshUtc = DateTime.MinValue;
    private static readonly HashSet<(int Year, int Month)> ArchiveAttempted = [];

    public static void Invalidate()
    {
        _lastRecentRefreshUtc = DateTime.MinValue;
        lock (ArchiveAttempted) ArchiveAttempted.Clear();
    }

    /// <summary>Garantisce che in cache ci siano le temperature dell'intervallo richiesto e le restituisce.</summary>
    public async Task<List<WeatherDay>> GetAsync(AppSettings s, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await Lock.WaitAsync(ct);
        try
        {
            var today = clock.Today;
            if (DateTime.UtcNow - _lastRecentRefreshUtc > RefreshEvery)
            {
                try
                {
                    var recent = await FetchAsync(
                        $"https://api.open-meteo.com/v1/forecast?latitude={F(s.Latitude)}&longitude={F(s.Longitude)}" +
                        $"&hourly=temperature_2m&timezone=Europe%2FRome&past_days={RecentDays}&forecast_days=7", ct);
                    await repo.UpsertAsync(recent, ct);
                    _lastRecentRefreshUtc = DateTime.UtcNow;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
                {
                    logger.LogWarning(ex, "Aggiornamento meteo recente non riuscito");
                }
            }

            var cached = await repo.ListAsync(from, to, ct);
            var have = cached.Select(d => d.Date).ToHashSet();
            var archiveLimit = today.AddDays(-RecentDays + 2);
            var missing = Enumerable.Range(0, Math.Max(0, to.DayNumber - from.DayNumber + 1))
                .Select(from.AddDays)
                .Where(d => d < archiveLimit && !have.Contains(d))
                .ToList();

            if (missing.Count > 0)
            {
                var months = missing.Select(d => (d.Year, d.Month)).Distinct().ToList();
                lock (ArchiveAttempted) months = months.Where(m => ArchiveAttempted.Add(m)).ToList();
                if (months.Count > 0)
                {
                    var start = missing.Min();
                    var end = missing.Max();
                    try
                    {
                        var archive = await FetchAsync(
                            $"https://archive-api.open-meteo.com/v1/archive?latitude={F(s.Latitude)}&longitude={F(s.Longitude)}" +
                            $"&hourly=temperature_2m&timezone=Europe%2FRome&start_date={start:yyyy-MM-dd}&end_date={end:yyyy-MM-dd}", ct);
                        await repo.UpsertAsync(archive, ct);
                        cached = await repo.ListAsync(from, to, ct);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
                    {
                        logger.LogWarning(ex, "Download archivio meteo non riuscito");
                        lock (ArchiveAttempted) foreach (var m in months) ArchiveAttempted.Remove(m);
                    }
                }
            }
            return cached;
        }
        finally
        {
            Lock.Release();
        }
    }

    private async Task<List<WeatherDay>> FetchAsync(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return ParseHourly(doc.RootElement);
    }

    /// <summary>Aggrega le temperature orarie in media/min/max giornaliere (servono almeno 18 ore).</summary>
    public static List<WeatherDay> ParseHourly(JsonElement root)
    {
        var hourly = root.GetProperty("hourly");
        var times = hourly.GetProperty("time").EnumerateArray().Select(t => t.GetString()!).ToList();
        var temps = hourly.GetProperty("temperature_2m").EnumerateArray()
            .Select(t => t.ValueKind == JsonValueKind.Number ? t.GetDouble() : (double?)null).ToList();

        return times.Zip(temps)
            .Where(x => x.Second is not null)
            .GroupBy(x => DateOnly.ParseExact(x.First[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Where(g => g.Count() >= 18)
            .Select(g =>
            {
                var values = g.Select(x => x.Second!.Value).ToList();
                return new WeatherDay(g.Key, values.Average(), values.Min(), values.Max());
            })
            .ToList();
    }

    private static string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}
