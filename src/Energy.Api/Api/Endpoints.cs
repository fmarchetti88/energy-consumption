using System.Security.Claims;
using Energy.Api.Data;
using Energy.Api.Domain;
using Energy.Api.Services;

namespace Energy.Api.Api;

public static class Endpoints
{
    public static void MapApi(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/login", async (LoginRequest req, AuthService service, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrEmpty(req.Password))
                return Results.BadRequest(Problem("Inserisci utente e password."));
            var result = await service.LoginAsync(req.Username, req.Password, ct);
            return result is { } r
                ? Results.Ok(new LoginResponse(r.Token, r.ExpiresAt, r.Username))
                : Results.Json(Problem("Utente o password non corretti."), statusCode: 401);
        }).RequireRateLimiting("login");

        auth.MapPut("/password", async (ChangePasswordRequest req, ClaimsPrincipal user, AuthService service, CancellationToken ct) =>
        {
            if (req.NewPassword is null || req.NewPassword.Length < 8)
                return Results.BadRequest(Problem("La nuova password deve avere almeno 8 caratteri."));
            int id = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub") ?? "0");
            return await service.ChangePasswordAsync(id, req.CurrentPassword, req.NewPassword, ct)
                ? Results.NoContent()
                : Results.BadRequest(Problem("La password attuale non è corretta."));
        }).RequireAuthorization();

        var api = app.MapGroup("/api").RequireAuthorization();

        // ---- Letture ----
        api.MapGet("/readings", async (ReadingRepository repo, CancellationToken ct) =>
            Views.Readings(await repo.ListAsync(ct)).AsEnumerable().Reverse());

        api.MapPost("/readings", async (ReadingRequest req, ReadingRepository repo, Clock clock, CancellationToken ct) =>
        {
            var error = await ValidateReading(repo, req.ReadAt, req.Value, null, clock, ct);
            if (error is not null) return Results.BadRequest(Problem(error));
            var id = await repo.InsertAsync(Truncate(req.ReadAt), req.Value, Clean(req.Note), ct);
            return Results.Ok(Views.Readings(await repo.ListAsync(ct)).First(r => r.Id == id));
        });

        api.MapPut("/readings/{id:long}", async (long id, ReadingRequest req, ReadingRepository repo, Clock clock, CancellationToken ct) =>
        {
            if (await repo.GetAsync(id, ct) is null) return Results.NotFound();
            var error = await ValidateReading(repo, req.ReadAt, req.Value, id, clock, ct);
            if (error is not null) return Results.BadRequest(Problem(error));
            await repo.UpdateAsync(id, Truncate(req.ReadAt), req.Value, Clean(req.Note), ct);
            return Results.Ok(Views.Readings(await repo.ListAsync(ct)).First(r => r.Id == id));
        });

        api.MapDelete("/readings/{id:long}", async (long id, ReadingRepository repo, CancellationToken ct) =>
            await repo.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());

        // ---- Diario ----
        api.MapGet("/daily-logs", async (DateOnly? from, DateOnly? to, DailyLogRepository repo, CancellationToken ct) =>
            (await repo.ListAsync(ct))
                .Where(l => (from is null || l.Date >= from) && (to is null || l.Date <= to))
                .OrderByDescending(l => l.Date)
                .Select(DailyLogDto.From));

        api.MapGet("/daily-logs/{date}", async (DateOnly date, DailyLogRepository repo, CancellationToken ct) =>
            await repo.GetAsync(date, ct) is { } l ? Results.Ok(DailyLogDto.From(l)) : Results.NoContent());

        api.MapPut("/daily-logs/{date}", async (DateOnly date, DailyLogRequest req, DailyLogRepository repo, CancellationToken ct) =>
        {
            var error = ValidateLog(req.Showers, req.FireplaceHours, req.SplitLivingHours, req.SplitStudyHours, req.SetpointDay, req.SetpointNight);
            if (error is not null) return Results.BadRequest(Problem(error));
            var log = new DailyLog(date, req.Showers, req.FireplaceHours, req.SplitLivingHours, req.SplitStudyHours,
                req.SetpointDay, req.SetpointNight, Clean(req.Note));
            await repo.UpsertAsync(log, ct);
            return Results.Ok(DailyLogDto.From(log));
        });

        api.MapDelete("/daily-logs/{date}", async (DateOnly date, DailyLogRepository repo, CancellationToken ct) =>
            await repo.DeleteAsync(date, ct) ? Results.NoContent() : Results.NotFound());

        // ---- Inserimento rapido ----
        api.MapPost("/entries", async (EntryRequest req, ReadingRepository readings, DailyLogRepository logs,
            AnalysisService analysis, Clock clock, CancellationToken ct) =>
        {
            var error = ValidateLog(req.Showers, req.FireplaceHours, req.SplitLivingHours, req.SplitStudyHours, req.SetpointDay, req.SetpointNight);
            if (error is null && req.Value is double v)
                error = await ValidateReading(readings, req.ReadAt ?? clock.Now, v, null, clock, ct);
            if (error is not null) return Results.BadRequest(Problem(error));

            long? readingId = null;
            if (req.Value is double value)
                readingId = await readings.InsertAsync(Truncate(req.ReadAt ?? clock.Now), value, null, ct);

            var log = new DailyLog(req.Date, req.Showers, req.FireplaceHours, req.SplitLivingHours, req.SplitStudyHours,
                req.SetpointDay, req.SetpointNight, Clean(req.Note));
            await logs.UpsertAsync(log, ct);

            var snapshot = await analysis.LoadAsync(ct);
            var all = Views.Readings(snapshot.Readings);
            var reading = readingId is null ? null : all.First(r => r.Id == readingId);
            IntervalDto? interval = null;
            if (reading is not null)
            {
                int idx = snapshot.Intervals.FindIndex(i => i.End == reading.ReadAt);
                interval = Views.IntervalAt(snapshot, idx);
            }
            return Results.Ok(new EntryResponse(reading, DailyLogDto.From(log), interval));
        });

        // ---- Analisi ----
        api.MapGet("/dashboard", async (AnalysisService analysis, CancellationToken ct) =>
            Views.Dashboard(await analysis.LoadAsync(ct)));

        api.MapGet("/consumption", async (string? granularity, DateOnly? from, DateOnly? to, AnalysisService analysis, CancellationToken ct) =>
        {
            var g = granularity?.ToLowerInvariant() switch
            {
                "week" => Granularity.Week,
                "month" => Granularity.Month,
                _ => Granularity.Day,
            };
            return Views.Consumption(await analysis.LoadAsync(ct), g, from, to);
        });

        api.MapGet("/analysis", async (AnalysisService analysis, CancellationToken ct) =>
            Views.Analysis(await analysis.LoadAsync(ct)));

        // ---- Impostazioni ----
        api.MapGet("/settings", (SettingsRepository repo, CancellationToken ct) => repo.GetAsync(ct));

        api.MapPut("/settings", async (AppSettings req, SettingsRepository repo, WeatherRepository weather, CancellationToken ct) =>
        {
            var error = ValidateSettings(req);
            if (error is not null) return Results.BadRequest(Problem(error));
            var current = await repo.GetAsync(ct);
            await repo.SaveAsync(req, ct);
            if (Math.Abs(current.Latitude - req.Latitude) > 1e-4 || Math.Abs(current.Longitude - req.Longitude) > 1e-4)
            {
                await weather.ClearAsync(ct);
                WeatherService.Invalidate();
            }
            return Results.Ok(req);
        });
    }

    private static object Problem(string message) => new { message };

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(500, s.Trim().Length)];

    private static DateTime Truncate(DateTime d) =>
        DateTime.SpecifyKind(new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0), DateTimeKind.Unspecified);

    private static async Task<string?> ValidateReading(ReadingRepository repo, DateTime readAt, double value, long? id, Clock clock, CancellationToken ct)
    {
        if (value < 0 || value > 999_999_999) return "Valore del contatore non valido.";
        readAt = Truncate(readAt);
        if (readAt > clock.Now.AddHours(1)) return "La data della lettura è nel futuro.";
        if (await repo.ExistsAtAsync(readAt, id, ct)) return "Esiste già una lettura con la stessa data e ora.";
        var all = (await repo.ListAsync(ct)).Where(r => r.Id != id).ToList();
        var prev = all.Where(r => r.ReadAt < readAt).MaxBy(r => r.ReadAt);
        var next = all.Where(r => r.ReadAt > readAt).MinBy(r => r.ReadAt);
        if (prev is not null && value < prev.Value)
            return $"Il valore è inferiore alla lettura precedente ({prev.Value:N3} m³ del {prev.ReadAt:dd/MM HH:mm}).";
        if (next is not null && value > next.Value)
            return $"Il valore è superiore alla lettura successiva ({next.Value:N3} m³ del {next.ReadAt:dd/MM HH:mm}).";
        if (prev is not null)
        {
            double days = (readAt - prev.ReadAt).TotalDays;
            if (value - prev.Value > Math.Max(days, 1) * 40)
                return $"Consumo di {value - prev.Value:N1} m³ in {days:N1} giorni: sembra un errore di battitura.";
        }
        return null;
    }

    private static string? ValidateLog(int showers, double fire, double living, double study, double? spDay, double? spNight)
    {
        if (showers is < 0 or > 30) return "Numero di docce non valido.";
        if (fire is < 0 or > 24 || living is < 0 or > 24 || study is < 0 or > 24) return "Le ore devono essere tra 0 e 24.";
        if (spDay is < 10 or > 28 || spNight is < 10 or > 28) return "Temperatura del termostato non valida (10–28 °C).";
        return null;
    }

    private static string? ValidateSettings(AppSettings s)
    {
        if (s.GasPricePerM3 <= 0 || s.ElectricityPricePerKwh <= 0 || s.WoodPricePerKg < 0) return "I prezzi devono essere positivi.";
        if (s.SplitScop is < 1 or > 8) return "SCOP non valido (1–8).";
        if (s.GasUsefulKwhPerM3 is < 5 or > 12) return "kWh per m³ non valido (5–12).";
        if (s.FireplaceEfficiency is <= 0 or > 1) return "Rendimento del camino tra 0 e 1.";
        if (s.Latitude is < -90 or > 90 || s.Longitude is < -180 or > 180) return "Coordinate non valide.";
        if (s.BaseTemperature is < 10 or > 24) return "Temperatura base tra 10 e 24 °C (o vuota per automatica).";
        if (s.NightHours is < 0 or > 24) return "Ore notturne tra 0 e 24.";
        if (s.HouseAreaM2 <= 0) return "Superficie non valida.";
        return null;
    }
}
