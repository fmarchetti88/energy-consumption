using Energy.Api.Domain;
using Energy.Api.Services;

namespace Energy.Api.Api;

/// <summary>Costruisce le risposte delle API a partire dalla fotografia dei dati.</summary>
public static class Views
{
    public static List<ReadingDto> Readings(IReadOnlyList<Reading> readings)
    {
        var sorted = readings.OrderBy(r => r.ReadAt).ToList();
        return sorted.Select((r, i) =>
        {
            if (i == 0) return new ReadingDto(r.Id, r.ReadAt, r.Value, r.Note, null, null, null);
            var prev = sorted[i - 1];
            double days = (r.ReadAt - prev.ReadAt).TotalHours / 24;
            double delta = r.Value - prev.Value;
            return new ReadingDto(r.Id, r.ReadAt, r.Value, r.Note, Math.Round(delta, 3), Math.Round(days, 2),
                days > 0 ? Math.Round(delta / days, 3) : null);
        }).ToList();
    }

    public static IntervalDto? IntervalAt(Snapshot s, int index)
    {
        if (index < 0 || index >= s.Intervals.Count) return null;
        var interval = s.Intervals[index];
        double days = interval.LengthDays;
        double? expected = null;
        if (s.Model is not null && s.Context.Features(interval, s.BaseTemperature) is { } f)
            expected = Math.Max(0, s.Model.Predict(f));
        var temps = interval.Days.Select(d => s.Context.Get(d.Date)?.TMean).Where(t => t is not null).Select(t => t!.Value).ToList();
        double? prevPerDay = index > 0 ? s.Intervals[index - 1].Consumption / s.Intervals[index - 1].LengthDays : null;
        return new IntervalDto(
            interval.Start, interval.End, Math.Round(days, 2), Math.Round(interval.Consumption, 3),
            Math.Round(interval.Consumption / days, 3),
            expected is null ? null : Math.Round(expected.Value / days, 3),
            expected is > 0.05 ? Math.Round((interval.Consumption / expected.Value - 1) * 100, 1) : null,
            prevPerDay is null ? null : Math.Round(prevPerDay.Value, 3),
            temps.Count > 0 ? Math.Round(temps.Average(), 1) : null,
            Math.Round(interval.Consumption * s.Settings.GasPricePerM3, 2));
    }

    public static ModelSummaryDto ModelSummary(Snapshot s) => new(
        s.Model is not null,
        s.Model?.Intervals ?? 0,
        Math.Round(s.Model?.DaysCovered ?? 0, 1),
        s.Model is null ? null : Math.Round(s.Model.R2, 3),
        s.BaseTemperature,
        s.Model is null ? Math.Max(0, ConsumptionModel.MinIntervals + 1 - s.Readings.Count) : 0);

    public static TotalsDto Totals(Snapshot s, IEnumerable<DayConsumption> days)
    {
        var list = days.ToList();
        double gas = list.Sum(d => d.Gas);
        double hdd = list.Sum(d => s.Context.Get(d.Date)?.TMean is double t ? DayContext.Hdd(t, s.BaseTemperature) : 0);
        double? expected = list.Count > 0 && list.All(d => d.Expected is not null) ? Math.Round(list.Sum(d => d.Expected!.Value), 2) : null;
        return new TotalsDto(Math.Round(gas, 2), Math.Round(gas * s.Settings.GasPricePerM3, 2), Math.Round(hdd, 1),
            hdd > 5 ? Math.Round(gas / hdd, 3) : null, list.Count, expected);
    }

    public static DaySeriesDto DaySeries(Snapshot s, DayConsumption d)
    {
        var input = s.Context.Get(d.Date);
        double? t = input?.TMean;
        return new DaySeriesDto(d.Date, Math.Round(d.Gas, 3), d.Expected is null ? null : Math.Round(d.Expected.Value, 3),
            d.Estimated, t is null ? null : Math.Round(t.Value, 1), t is null ? 0 : Math.Round(DayContext.Hdd(t.Value, s.BaseTemperature), 1),
            input?.Showers ?? 0, input?.Fireplace ?? 0, input?.SplitLiving ?? 0, input?.SplitStudy ?? 0);
    }

    public static DashboardDto Dashboard(Snapshot s)
    {
        var readings = Readings(s.Readings);
        var today = s.Today;
        WeatherDto? Weather(DateOnly d)
        {
            if (!s.Weather.TryGetValue(d, out var w)) return null;
            double? expected = s.Model is not null && s.Context.Features(d, s.BaseTemperature) is { } f
                ? Math.Round(Math.Max(0, s.Model.Predict(f)), 2) : null;
            return new WeatherDto(d, Math.Round(w.TMean, 1), Math.Round(w.TMin, 1), Math.Round(w.TMax, 1), expected);
        }

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var seasonStart = new DateOnly(today.Month >= 9 ? today.Year : today.Year - 1, 9, 1);
        var advice = Advisor.Build(s.Settings, s.Model, s.Context, today,
            s.Weather.TryGetValue(today, out var wt) ? wt.TMean : null,
            s.Weather.TryGetValue(today.AddDays(1), out var wtm) ? wtm.TMean : null,
            s.Readings.Count > 0 ? s.Readings[^1].ReadAt : null, s.Now);

        return new DashboardDto(
            readings.Count > 0 ? readings[^1] : null,
            IntervalAt(s, s.Intervals.Count - 1),
            Weather(today),
            Enumerable.Range(1, 6).Select(i => Weather(today.AddDays(i))).Where(w => w is not null).Select(w => w!).ToList(),
            Totals(s, s.Days.Where(d => d.Date >= monthStart)),
            Totals(s, s.Days.Where(d => d.Date > today.AddDays(-30))),
            Totals(s, s.Days.Where(d => d.Date >= seasonStart)),
            s.Days.Where(d => d.Date > today.AddDays(-30)).Select(d => DaySeries(s, d)).ToList(),
            advice,
            ModelSummary(s),
            s.Logs.TryGetValue(today, out var log) ? DailyLogDto.From(log) : null,
            s.Now);
    }

    public static ConsumptionDto Consumption(Snapshot s, Granularity g, DateOnly? from, DateOnly? to)
    {
        var days = s.Days.Where(d => (from is null || d.Date >= from) && (to is null || d.Date <= to)).ToList();
        var periods = DailyAllocation.Aggregate(days, g, s.Context, s.BaseTemperature, s.Settings.GasPricePerM3);
        return new ConsumptionDto(g, periods, Totals(s, days));
    }

    public static AnalysisDto Analysis(Snapshot s)
    {
        var m = s.Model;
        var settings = s.Settings;
        double? Coef(int f) => m is not null && m.Has(f) ? m.Beta[Array.IndexOf(m.Included, f)] : null;

        double? k = Coef(Feature.Hdd);
        var heatingDays = s.Days.Where(d => s.Context.Get(d.Date)?.TMean is double t && DayContext.Hdd(t, s.BaseTemperature) > 0).ToList();

        // Effetti netti per ora (somma dei coefficienti ritardati)
        Effect? fire = m is null ? null : m.Has(Feature.FireLag)
            ? m.Combine((Feature.Fire0, 1), (Feature.FireLag, 2)) : m.Combine((Feature.Fire0, 1));
        Effect? living = m is null ? null : m.Has(Feature.SplitLivingLag)
            ? m.Combine((Feature.SplitLiving0, 1), (Feature.SplitLivingLag, 1)) : m.Combine((Feature.SplitLiving0, 1));
        Effect? study = m?.Combine((Feature.SplitStudy, 1));
        Effect? setpoint = m?.Combine((Feature.Setpoint, 1));

        int Usage(Func<DayInput, double> sel) => s.Context is { } c
            ? s.Days.Count(d => c.Get(d.Date) is { } i && sel(i) >= 0.5) : 0;

        double? Net(Effect? e, double otherCostHour) => e is null ? null
            : Math.Round(-e.Value * settings.GasPricePerM3 - otherCostHour, 3);

        var effects = new List<EffectDto>
        {
            new("fireplace", "Camino", "m³ di metano per ora di camino, inclusi i 2 giorni successivi (negativo = risparmio)",
                Round(fire?.Value), Round(fire?.StdError), fire?.Confidence,
                Net(fire, settings.WoodKgPerHour * settings.WoodPricePerKg), Usage(i => i.Fireplace)),
            new("splitLiving", "Split sala", "m³ di metano per ora di split in sala, incluso il giorno dopo (negativo = risparmio)",
                Round(living?.Value), Round(living?.StdError), living?.Confidence,
                Net(living, settings.SplitLivingKw * settings.ElectricityPricePerKwh), Usage(i => i.SplitLiving)),
            new("splitStudy", "Split studio", "m³ di metano per ora di split nello studio (negativo = risparmio)",
                Round(study?.Value), Round(study?.StdError), study?.Confidence,
                Net(study, settings.SplitStudyKw * settings.ElectricityPricePerKwh), Usage(i => i.SplitStudy)),
            new("setpoint", "Termostato", "m³ di metano al giorno per ogni °C in più di temperatura impostata",
                Round(setpoint?.Value), Round(setpoint?.StdError), setpoint?.Confidence, null, 0),
        };

        // Scarti rispetto al modello di riferimento (senza camino/split), giorno per giorno
        var residuals = new Dictionary<DateOnly, double>();
        if (s.BaselineModel is { } b)
            foreach (var d in s.Days.Where(d => !d.Estimated))
                if (s.Context.Features(d.Date, s.BaseTemperature) is { } f)
                    residuals[d.Date] = d.Gas - b.Predict(f);

        List<ResidualGroupDto> Timeline(Func<DayInput, double> sel, int lags)
        {
            bool On(DateOnly d) => s.Context.Get(d) is { } i && sel(i) >= 0.5;
            var groups = new List<ResidualGroupDto>();
            var none = residuals.Where(r => Enumerable.Range(0, lags + 1).All(l => !On(r.Key.AddDays(-l))))
                .Where(r => s.Context.Get(r.Key)?.TMean is double t && DayContext.Hdd(t, s.BaseTemperature) > 0).ToList();
            groups.Add(new("Nessun utilizzo", none.Count > 0 ? Math.Round(none.Average(r => r.Value), 2) : null, none.Count));
            for (int l = 0; l <= lags; l++)
            {
                var lag = l;
                var g = residuals.Where(r => On(r.Key.AddDays(-lag)) && (lag == 0 || !On(r.Key))).ToList();
                string label = lag switch { 0 => "Giorno di utilizzo", 1 => "Giorno dopo", _ => $"{lag} giorni dopo" };
                groups.Add(new(label, g.Count > 0 ? Math.Round(g.Average(r => r.Value), 2) : null, g.Count));
            }
            return groups;
        }

        var signature = s.Days
            .Where(d => s.Context.Get(d.Date)?.TMean is not null)
            .Select(d =>
            {
                var i = s.Context.Get(d.Date)!;
                return new SignaturePointDto(d.Date, Math.Round(i.TMean!.Value, 1), Math.Round(d.Gas, 2), d.Estimated,
                    i.Fireplace >= 0.5, i.SplitLiving + i.SplitStudy >= 0.5);
            }).ToList();

        var line = new List<SignatureLineDto>();
        if (m is not null && signature.Count > 0)
        {
            double avgShowers = s.Days.Select(d => s.Context.Get(d.Date)?.Showers ?? 0).DefaultIfEmpty(0).Average();
            double spAvg = (settings.DefaultSetpointDay * (24 - settings.NightHours) + settings.DefaultSetpointNight * settings.NightHours) / 24;
            double min = Math.Floor(signature.Min(p => p.TMean)) - 1, max = Math.Ceiling(signature.Max(p => p.TMean)) + 1;
            for (double t = min; t <= max; t += 0.5)
            {
                var f = new double[Feature.Count];
                f[Feature.Days] = 1;
                f[Feature.Hdd] = DayContext.Hdd(t, s.BaseTemperature);
                f[Feature.Showers] = avgShowers;
                f[Feature.Setpoint] = spAvg - Feature.ReferenceSetpoint;
                line.Add(new SignatureLineDto(t, Math.Round(Math.Max(0, m.Predict(f)), 3)));
            }
        }

        var heatCosts = Enumerable.Range(-4, 23).Select(t =>
        {
            var c = Advisor.Costs(settings, t);
            return new HeatCostPointDto(t, Math.Round(c.Gas, 4), Math.Round(c.SplitAtTemperature, 4), Math.Round(c.Wood, 4));
        }).ToList();

        double totalHdd = heatingDays.Sum(d => DayContext.Hdd(s.Context.Get(d.Date)!.TMean!.Value, s.BaseTemperature));
        double? observedK = totalHdd > 20 ? heatingDays.Sum(d => d.Gas) / totalHdd : null;
        double? gasPerHdd = k ?? observedK;

        return new AnalysisDto(
            ModelSummary(s),
            m?.Coefficients() ?? [],
            Round(gasPerHdd),
            gasPerHdd is null ? null : Math.Round(gasPerHdd.Value / settings.HouseAreaM2 * 100, 4),
            Round(Coef(Feature.Days)),
            Round(Coef(Feature.Showers)),
            Round(m?.DailyStdError),
            effects,
            Timeline(i => i.Fireplace, 2),
            Timeline(i => i.SplitLiving, 1),
            signature,
            line,
            heatCosts,
            DailyAllocation.Aggregate(s.Days, Granularity.Month, s.Context, s.BaseTemperature, settings.GasPricePerM3));
    }

    private static double? Round(double? v, int digits = 3) => v is null ? null : Math.Round(v.Value, digits);
}
