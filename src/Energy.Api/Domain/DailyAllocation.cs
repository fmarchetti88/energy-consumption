using System.Globalization;

namespace Energy.Api.Domain;

/// <summary>Consumo attribuito a un giorno.</summary>
/// <param name="Estimated">True se il giorno è coperto da un intervallo lungo (lettura saltata).</param>
/// <param name="Expected">Consumo previsto dal modello per quel giorno (se disponibile).</param>
public sealed record DayConsumption(DateOnly Date, double Gas, bool Estimated, double? Expected);

public sealed record PeriodConsumption(
    string Key,
    string Label,
    DateOnly From,
    DateOnly To,
    double Gas,
    double? Expected,
    double Hdd,
    double? TMean,
    double Cost,
    double EstimatedShare,
    int Days);

public enum Granularity { Day, Week, Month }

public static class DailyAllocation
{
    /// <summary>Oltre questa durata un intervallo viene considerato "lettura saltata".</summary>
    public const double EstimatedThresholdDays = 1.5;
    /// <summary>Senza modello: peso giornaliero = gradi giorno + questo valore (quota fissa in "gradi giorno").</summary>
    public const double FallbackBaseHdd = 3.0;

    /// <summary>
    /// Ripartisce il consumo di ogni intervallo sui giorni coperti, in proporzione al consumo previsto
    /// per ciascun giorno. Restituisce solo i giorni interamente coperti dalle letture.
    /// </summary>
    public static List<DayConsumption> Allocate(IReadOnlyList<Interval> intervals, DayContext ctx, FittedModel? model, double baseT)
    {
        var gas = new Dictionary<DateOnly, double>();
        var coverage = new Dictionary<DateOnly, double>();
        var estimated = new HashSet<DateOnly>();

        foreach (var interval in intervals)
        {
            var weights = interval.Days.Select(d => d.Fraction * DayWeight(d.Date, ctx, model, baseT)).ToList();
            double total = weights.Sum();
            for (int i = 0; i < interval.Days.Count; i++)
            {
                var (date, fraction) = interval.Days[i];
                double share = total > 0 ? weights[i] / total : fraction / interval.LengthDays;
                gas[date] = gas.GetValueOrDefault(date) + interval.Consumption * share;
                coverage[date] = coverage.GetValueOrDefault(date) + fraction;
                if (interval.LengthDays > EstimatedThresholdDays) estimated.Add(date);
            }
        }

        return gas.Keys.Where(d => coverage[d] >= 0.999).Order()
            .Select(d =>
            {
                double? expected = null;
                if (model is not null && ctx.Features(d, baseT) is { } f) expected = Math.Max(0, model.Predict(f));
                return new DayConsumption(d, gas[d], estimated.Contains(d), expected);
            })
            .ToList();
    }

    private static double DayWeight(DateOnly date, DayContext ctx, FittedModel? model, double baseT)
    {
        var f = ctx.Features(date, baseT);
        if (f is null) return 1;
        if (model is not null) return Math.Max(0.05, model.Predict(f));
        return f[Feature.Hdd] + FallbackBaseHdd;
    }

    public static List<PeriodConsumption> Aggregate(
        IEnumerable<DayConsumption> days, Granularity granularity, DayContext ctx, double baseT, double gasPrice)
    {
        var culture = CultureInfo.GetCultureInfo("it-IT");
        return days.GroupBy(d => PeriodStart(d.Date, granularity))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var list = g.ToList();
                var temps = list.Select(d => ctx.Get(d.Date)?.TMean).Where(t => t is not null).Select(t => t!.Value).ToList();
                double hdd = temps.Sum(t => DayContext.Hdd(t, baseT));
                double gas = list.Sum(d => d.Gas);
                double? expected = list.All(d => d.Expected is not null) ? list.Sum(d => d.Expected!.Value) : null;
                var end = PeriodEnd(g.Key, granularity);
                string label = granularity switch
                {
                    Granularity.Day => g.Key.ToString("ddd d MMM", culture),
                    Granularity.Week => $"{g.Key.ToString("d MMM", culture)} – {end.ToString("d MMM", culture)}",
                    _ => culture.TextInfo.ToTitleCase(g.Key.ToString("MMMM yyyy", culture)),
                };
                return new PeriodConsumption(
                    g.Key.ToString("yyyy-MM-dd"), label, g.Key, end,
                    Math.Round(gas, 3), expected is null ? null : Math.Round(expected.Value, 3),
                    Math.Round(hdd, 1), temps.Count > 0 ? Math.Round(temps.Average(), 1) : null,
                    Math.Round(gas * gasPrice, 2),
                    list.Count(d => d.Estimated) / (double)list.Count, list.Count);
            })
            .ToList();
    }

    public static DateOnly PeriodStart(DateOnly date, Granularity granularity) => granularity switch
    {
        Granularity.Day => date,
        Granularity.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
        _ => new DateOnly(date.Year, date.Month, 1),
    };

    public static DateOnly PeriodEnd(DateOnly start, Granularity granularity) => granularity switch
    {
        Granularity.Day => start,
        Granularity.Week => start.AddDays(6),
        _ => start.AddMonths(1).AddDays(-1),
    };
}
