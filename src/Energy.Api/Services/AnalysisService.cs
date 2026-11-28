using Energy.Api.Data;
using Energy.Api.Domain;

namespace Energy.Api.Services;

/// <summary>Fotografia di tutti i dati e del modello stimato, calcolata a ogni richiesta (i dati sono pochi).</summary>
public sealed class Snapshot
{
    public required AppSettings Settings { get; init; }
    public required List<Reading> Readings { get; init; }
    public required Dictionary<DateOnly, DailyLog> Logs { get; init; }
    public required Dictionary<DateOnly, WeatherDay> Weather { get; init; }
    public required DayContext Context { get; init; }
    public required FittedModel? Model { get; init; }
    /// <summary>Modello di riferimento (solo quota fissa, gradi giorno e docce) per vedere gli scarti.</summary>
    public required FittedModel? BaselineModel { get; init; }
    public required double BaseTemperature { get; init; }
    public required List<Interval> Intervals { get; init; }
    public required List<DayConsumption> Days { get; init; }
    public required DateOnly Today { get; init; }
    public required DateTime Now { get; init; }
}

public sealed class AnalysisService(
    SettingsRepository settingsRepo,
    ReadingRepository readingRepo,
    DailyLogRepository logRepo,
    WeatherService weather,
    Clock clock)
{
    public async Task<Snapshot> LoadAsync(CancellationToken ct = default)
    {
        var settings = await settingsRepo.GetAsync(ct);
        var readings = await readingRepo.ListAsync(ct);
        var logs = await logRepo.ListAsync(ct);
        var today = clock.Today;

        var first = new[]
        {
            readings.Count > 0 ? DateOnly.FromDateTime(readings[0].ReadAt) : today,
            logs.Count > 0 ? logs[0].Date : today,
            today.AddDays(-30),
        }.Min().AddDays(-3);
        var last = today.AddDays(7);

        var weatherDays = (await weather.GetAsync(settings, first, last, ct)).ToDictionary(w => w.Date);
        var logMap = logs.ToDictionary(l => l.Date);
        var ctx = BuildContext(settings, logMap, weatherDays, first, last);

        var modelIntervals = ConsumptionModel.BuildModelIntervals(readings);
        var model = ConsumptionModel.Fit(modelIntervals, ctx, settings.BaseTemperature);
        double baseT = model?.BaseTemperature ?? settings.BaseTemperature ?? ConsumptionModel.DefaultBaseTemperature;
        var baseline = ConsumptionModel.FitWithBase(modelIntervals, ctx, baseT, f => f == Feature.Showers);
        var intervals = ConsumptionModel.BuildIntervals(readings);
        var days = DailyAllocation.Allocate(intervals, ctx, model, baseT);

        return new Snapshot
        {
            Settings = settings,
            Readings = readings,
            Logs = logMap,
            Weather = weatherDays,
            Context = ctx,
            Model = model,
            BaselineModel = baseline,
            BaseTemperature = baseT,
            Intervals = intervals,
            Days = days,
            Today = today,
            Now = clock.Now,
        };
    }

    /// <summary>
    /// Unisce diario e meteo per ogni giorno. Il setpoint del termostato "si trascina" dall'ultimo
    /// giorno in cui è stato indicato (default dalle impostazioni).
    /// </summary>
    public static DayContext BuildContext(
        AppSettings s,
        IReadOnlyDictionary<DateOnly, DailyLog> logs,
        IReadOnlyDictionary<DateOnly, WeatherDay> weather,
        DateOnly from,
        DateOnly to)
    {
        var days = new Dictionary<DateOnly, DayInput>();
        // Giorni senza diario: docce stimate con la media dei giorni registrati (camino/split = 0)
        double avgShowers = logs.Count > 0 ? logs.Values.Average(l => l.Showers) : 0;
        double spDay = s.DefaultSetpointDay, spNight = s.DefaultSetpointNight;
        // il setpoint in vigore all'inizio è l'ultimo indicato prima di "from"
        foreach (var l in logs.Values.Where(l => l.Date < from).OrderBy(l => l.Date))
        {
            spDay = l.SetpointDay ?? spDay;
            spNight = l.SetpointNight ?? spNight;
        }
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            logs.TryGetValue(d, out var log);
            if (log is not null)
            {
                spDay = log.SetpointDay ?? spDay;
                spNight = log.SetpointNight ?? spNight;
            }
            double nightHours = Math.Clamp(s.NightHours, 0, 24);
            double spAvg = (spDay * (24 - nightHours) + spNight * nightHours) / 24;
            days[d] = new DayInput(d,
                weather.TryGetValue(d, out var w) ? w.TMean : null,
                log?.Showers ?? avgShowers,
                log?.FireplaceHours ?? 0,
                log?.SplitLivingHours ?? 0,
                log?.SplitStudyHours ?? 0,
                spAvg);
        }
        return new DayContext(days);
    }
}
