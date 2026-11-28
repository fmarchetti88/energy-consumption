using System.Text.Json;
using Dapper;
using Energy.Api.Domain;

namespace Energy.Api.Data;

public sealed class ReadingRepository(Database db)
{
    private const string GasMeter = "(SELECT id FROM meters WHERE code = 'gas')";

    private sealed class Row
    {
        public long Id { get; set; }
        public DateTime ReadAt { get; set; }
        public decimal Value { get; set; }
        public string? Note { get; set; }
        public Reading ToDomain() => new(Id, ReadAt, (double)Value, Note);
    }

    public async Task<List<Reading>> ListAsync(CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        var rows = await c.QueryAsync<Row>(
            $"SELECT id AS Id, read_at AS ReadAt, value AS Value, note AS Note FROM meter_readings WHERE meter_id = {GasMeter} ORDER BY read_at");
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task<Reading?> GetAsync(long id, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        var row = await c.QuerySingleOrDefaultAsync<Row>(
            "SELECT id AS Id, read_at AS ReadAt, value AS Value, note AS Note FROM meter_readings WHERE id = @id", new { id });
        return row?.ToDomain();
    }

    public async Task<bool> ExistsAtAsync(DateTime readAt, long? excludeId, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<int>(
            $"SELECT COUNT(*) FROM meter_readings WHERE meter_id = {GasMeter} AND read_at = @readAt AND id <> @id",
            new { readAt, id = excludeId ?? 0 }) > 0;
    }

    public async Task<long> InsertAsync(DateTime readAt, double value, string? note, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        // Due comandi separati sulla stessa connessione: TiDB non accetta più istruzioni in un comando
        await c.ExecuteAsync(
            $"""
            INSERT INTO meter_readings (meter_id, read_at, value, note, created_at)
            VALUES ({GasMeter}, @readAt, @value, @note, UTC_TIMESTAMP())
            """,
            new { readAt, value = (decimal)value, note });
        return await c.ExecuteScalarAsync<long>("SELECT LAST_INSERT_ID()");
    }

    public async Task<bool> UpdateAsync(long id, DateTime readAt, double value, string? note, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync(
            "UPDATE meter_readings SET read_at = @readAt, value = @value, note = @note WHERE id = @id",
            new { id, readAt, value = (decimal)value, note }) > 0;
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync("DELETE FROM meter_readings WHERE id = @id", new { id }) > 0;
    }
}

public sealed class DailyLogRepository(Database db)
{
    private sealed class Row
    {
        public DateTime LogDate { get; set; }
        public int Showers { get; set; }
        public decimal FireplaceHours { get; set; }
        public decimal SplitLivingHours { get; set; }
        public decimal SplitStudyHours { get; set; }
        public decimal? SetpointDay { get; set; }
        public decimal? SetpointNight { get; set; }
        public string? Note { get; set; }

        public DailyLog ToDomain() => new(
            DateOnly.FromDateTime(LogDate), Showers, (double)FireplaceHours, (double)SplitLivingHours,
            (double)SplitStudyHours, (double?)SetpointDay, (double?)SetpointNight, Note);
    }

    private const string Select = """
        SELECT log_date AS LogDate, showers AS Showers, fireplace_hours AS FireplaceHours,
               split_living_hours AS SplitLivingHours, split_study_hours AS SplitStudyHours,
               setpoint_day AS SetpointDay, setpoint_night AS SetpointNight, note AS Note
        FROM daily_logs
        """;

    public async Task<List<DailyLog>> ListAsync(CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return (await c.QueryAsync<Row>(Select + " ORDER BY log_date")).Select(r => r.ToDomain()).ToList();
    }

    public async Task<DailyLog?> GetAsync(DateOnly date, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        var row = await c.QuerySingleOrDefaultAsync<Row>(Select + " WHERE log_date = @d", new { d = date.ToDateTime(TimeOnly.MinValue) });
        return row?.ToDomain();
    }

    public async Task UpsertAsync(DailyLog log, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync("""
            INSERT INTO daily_logs (log_date, showers, fireplace_hours, split_living_hours, split_study_hours,
                                    setpoint_day, setpoint_night, note, updated_at)
            VALUES (@d, @showers, @fire, @living, @study, @spDay, @spNight, @note, UTC_TIMESTAMP())
            ON DUPLICATE KEY UPDATE showers = VALUES(showers), fireplace_hours = VALUES(fireplace_hours),
                split_living_hours = VALUES(split_living_hours), split_study_hours = VALUES(split_study_hours),
                setpoint_day = VALUES(setpoint_day), setpoint_night = VALUES(setpoint_night),
                note = VALUES(note), updated_at = VALUES(updated_at)
            """,
            new
            {
                d = log.Date.ToDateTime(TimeOnly.MinValue),
                showers = log.Showers,
                fire = (decimal)log.FireplaceHours,
                living = (decimal)log.SplitLivingHours,
                study = (decimal)log.SplitStudyHours,
                spDay = (decimal?)log.SetpointDay,
                spNight = (decimal?)log.SetpointNight,
                note = log.Note,
            });
    }

    public async Task<bool> DeleteAsync(DateOnly date, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteAsync("DELETE FROM daily_logs WHERE log_date = @d", new { d = date.ToDateTime(TimeOnly.MinValue) }) > 0;
    }
}

public sealed class WeatherRepository(Database db)
{
    private sealed class Row
    {
        public DateTime Day { get; set; }
        public decimal TMean { get; set; }
        public decimal TMin { get; set; }
        public decimal TMax { get; set; }
    }

    public async Task<List<WeatherDay>> ListAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        var rows = await c.QueryAsync<Row>(
            "SELECT day AS Day, t_mean AS TMean, t_min AS TMin, t_max AS TMax FROM weather_daily WHERE day BETWEEN @from AND @to ORDER BY day",
            new { from = from.ToDateTime(TimeOnly.MinValue), to = to.ToDateTime(TimeOnly.MinValue) });
        return rows.Select(r => new WeatherDay(DateOnly.FromDateTime(r.Day), (double)r.TMean, (double)r.TMin, (double)r.TMax)).ToList();
    }

    public async Task UpsertAsync(IEnumerable<WeatherDay> days, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        foreach (var d in days)
        {
            await c.ExecuteAsync("""
                INSERT INTO weather_daily (day, t_mean, t_min, t_max, updated_at)
                VALUES (@day, @mean, @min, @max, UTC_TIMESTAMP())
                ON DUPLICATE KEY UPDATE t_mean = VALUES(t_mean), t_min = VALUES(t_min), t_max = VALUES(t_max), updated_at = VALUES(updated_at)
                """,
                new { day = d.Date.ToDateTime(TimeOnly.MinValue), mean = (decimal)Math.Round(d.TMean, 2), min = (decimal)d.TMin, max = (decimal)d.TMax });
        }
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync("DELETE FROM weather_daily");
    }
}

public sealed class SettingsRepository(Database db)
{
    private const string Key = "app";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<AppSettings> GetAsync(CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        var json = await c.ExecuteScalarAsync<string?>("SELECT setting_value FROM settings WHERE setting_key = @Key", new { Key });
        return json is null ? new AppSettings() : JsonSerializer.Deserialize<AppSettings>(json, Json) ?? new AppSettings();
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync("""
            INSERT INTO settings (setting_key, setting_value) VALUES (@Key, @value)
            ON DUPLICATE KEY UPDATE setting_value = VALUES(setting_value)
            """, new { Key, value = JsonSerializer.Serialize(settings, Json) });
    }
}

public sealed record User(int Id, string Username, string PasswordHash);

public sealed class UserRepository(Database db)
{
    public async Task<User?> FindAsync(string username, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<User>(
            "SELECT id AS Id, username AS Username, password_hash AS PasswordHash FROM users WHERE username = @username",
            new { username });
    }

    public async Task<User?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.QuerySingleOrDefaultAsync<User>(
            "SELECT id AS Id, username AS Username, password_hash AS PasswordHash FROM users WHERE id = @id", new { id });
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        return await c.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM users");
    }

    public async Task CreateAsync(string username, string passwordHash, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync(
            "INSERT INTO users (username, password_hash, created_at) VALUES (@username, @passwordHash, UTC_TIMESTAMP())",
            new { username, passwordHash });
    }

    public async Task UpdatePasswordAsync(int id, string passwordHash, CancellationToken ct = default)
    {
        await using var c = await db.OpenAsync(ct);
        await c.ExecuteAsync("UPDATE users SET password_hash = @passwordHash WHERE id = @id", new { id, passwordHash });
    }
}
