namespace Energy.Api.Domain;

/// <summary>Le variabili del modello. L'ordine è quello del vettore delle feature giornaliere.</summary>
public static class Feature
{
    public const int Days = 0, Hdd = 1, Showers = 2, Fire0 = 3, FireLag = 4,
        SplitLiving0 = 5, SplitLivingLag = 6, SplitStudy = 7, Setpoint = 8;
    public const int Count = 9;

    public static readonly string[] Keys =
    [
        "base", "hdd", "showers", "fire0", "fireLag",
        "splitLiving0", "splitLivingLag", "splitStudy", "setpoint",
    ];

    public static readonly string[] Labels =
    [
        "Quota fissa (m³/giorno)",
        "m³ per grado giorno",
        "m³ per doccia",
        "Camino – giorno stesso (m³/ora)",
        "Camino – giorni successivi (m³/ora, per giorno)",
        "Split sala – giorno stesso (m³/ora)",
        "Split sala – giorno dopo (m³/ora)",
        "Split studio (m³/ora)",
        "Termostato (m³/giorno per °C sopra 19 °C)",
    ];

    /// <summary>Setpoint di riferimento per la variabile termostato.</summary>
    public const double ReferenceSetpoint = 19.0;
}

/// <summary>Intervallo tra due letture consecutive con i giorni che copre.</summary>
public sealed record Interval(
    DateTime Start,
    DateTime End,
    double Consumption,
    IReadOnlyList<(DateOnly Date, double Fraction)> Days)
{
    public double LengthDays => (End - Start).TotalHours / 24.0;

    public static Interval Create(DateTime start, DateTime end, double consumption)
    {
        var days = new List<(DateOnly, double)>();
        for (var d = start.Date; d < end; d = d.AddDays(1))
        {
            var from = start > d ? start : d;
            var next = d.AddDays(1);
            var to = end < next ? end : next;
            var fraction = (to - from).TotalHours / 24.0;
            if (fraction > 1e-9) days.Add((DateOnly.FromDateTime(d), fraction));
        }
        return new Interval(start, end, consumption, days);
    }
}

public enum Confidence { Low, Medium, High }

public sealed record Coefficient(string Key, string Label, double Value, double StdError, Confidence Confidence);

/// <summary>Combinazione lineare di coefficienti (es. effetto netto del camino) con il suo errore.</summary>
public sealed record Effect(double Value, double StdError, Confidence Confidence);

/// <summary>Contesto giornaliero: dati di input + temperatura base dei gradi giorno.</summary>
public sealed class DayContext
{
    private readonly IReadOnlyDictionary<DateOnly, DayInput> _days;

    public DayContext(IReadOnlyDictionary<DateOnly, DayInput> days) => _days = days;

    public DayInput? Get(DateOnly date) => _days.TryGetValue(date, out var d) ? d : null;

    public static double Hdd(double tMean, double baseT) => Math.Max(0, baseT - tMean);

    /// <summary>Vettore delle feature di un giorno; null se manca la temperatura.</summary>
    public double[]? Features(DateOnly date, double baseT)
    {
        var d = Get(date);
        if (d?.TMean is not double t) return null;
        var prev1 = Get(date.AddDays(-1));
        var prev2 = Get(date.AddDays(-2));
        var f = new double[Feature.Count];
        f[Feature.Days] = 1;
        f[Feature.Hdd] = Hdd(t, baseT);
        f[Feature.Showers] = d.Showers;
        f[Feature.Fire0] = d.Fireplace;
        f[Feature.FireLag] = (prev1?.Fireplace ?? 0) + (prev2?.Fireplace ?? 0);
        f[Feature.SplitLiving0] = d.SplitLiving;
        f[Feature.SplitLivingLag] = prev1?.SplitLiving ?? 0;
        f[Feature.SplitStudy] = d.SplitStudy;
        f[Feature.Setpoint] = d.SetpointAvg - Feature.ReferenceSetpoint;
        return f;
    }

    /// <summary>Somma delle feature dei giorni dell'intervallo, pesate per la frazione coperta.</summary>
    public double[]? Features(Interval interval, double baseT)
    {
        var sum = new double[Feature.Count];
        foreach (var (date, fraction) in interval.Days)
        {
            var f = Features(date, baseT);
            if (f is null) return null;
            for (int j = 0; j < Feature.Count; j++) sum[j] += f[j] * fraction;
        }
        return sum;
    }
}

public sealed class FittedModel
{
    public required double BaseTemperature { get; init; }
    public required int[] Included { get; init; }
    public required double[] Beta { get; init; }
    public required double[,] Covariance { get; init; }
    public required double R2 { get; init; }
    public required int Intervals { get; init; }
    public required double DaysCovered { get; init; }
    /// <summary>Errore tipico del consumo giornaliero (m³).</summary>
    public required double DailyStdError { get; init; }

    public bool Has(int feature) => Array.IndexOf(Included, feature) >= 0;

    public double Predict(double[] features)
    {
        double s = 0;
        for (int i = 0; i < Included.Length; i++) s += Beta[i] * features[Included[i]];
        return s;
    }

    /// <summary>Valore ed errore di Σ w_j·β_j; null se una feature richiesta non è nel modello.</summary>
    public Effect? Combine(params (int Feature, double Weight)[] terms)
    {
        var c = new double[Included.Length];
        foreach (var (feature, weight) in terms)
        {
            int idx = Array.IndexOf(Included, feature);
            if (idx < 0) return null;
            c[idx] += weight;
        }
        double value = 0, variance = 0;
        for (int i = 0; i < c.Length; i++)
        {
            value += c[i] * Beta[i];
            for (int j = 0; j < c.Length; j++) variance += c[i] * c[j] * Covariance[i, j];
        }
        double se = Math.Sqrt(Math.Max(0, variance));
        return new Effect(value, se, ConsumptionModel.ConfidenceOf(value, se, Intervals));
    }

    public IReadOnlyList<Coefficient> Coefficients() =>
        Included.Select((f, i) =>
        {
            double se = Math.Sqrt(Math.Max(0, Covariance[i, i]));
            return new Coefficient(Feature.Keys[f], Feature.Labels[f], Beta[i], se,
                ConsumptionModel.ConfidenceOf(Beta[i], se, Intervals));
        }).ToList();
}

/// <summary>
/// Modello lineare del consumo stimato direttamente sugli intervalli tra letture
/// (minimi quadrati pesati con leggera regolarizzazione delle variabili comportamentali).
/// </summary>
public static class ConsumptionModel
{
    public const double DefaultBaseTemperature = 18.0;
    /// <summary>Intervalli più brevi vengono uniti al successivo: troppo rumorosi.</summary>
    public const double MinIntervalDays = 0.75;
    public const int MinIntervals = 4;
    private const double RidgeFactor = 0.05;

    public static Confidence ConfidenceOf(double value, double se, int intervals)
    {
        double t = se > 0 ? Math.Abs(value) / se : double.PositiveInfinity;
        var c = t >= 3 ? Confidence.High : t >= 1.5 ? Confidence.Medium : Confidence.Low;
        if (intervals < 15 && c == Confidence.High) c = Confidence.Medium;
        return c;
    }

    /// <summary>Intervalli tra letture consecutive (senza unione).</summary>
    public static List<Interval> BuildIntervals(IEnumerable<Reading> readings)
    {
        var sorted = readings.OrderBy(r => r.ReadAt).ToList();
        var result = new List<Interval>();
        for (int i = 1; i < sorted.Count; i++)
        {
            var delta = sorted[i].Value - sorted[i - 1].Value;
            if (delta < 0 || sorted[i].ReadAt <= sorted[i - 1].ReadAt) continue; // contatore sostituito o errore
            result.Add(Interval.Create(sorted[i - 1].ReadAt, sorted[i].ReadAt, delta));
        }
        return result;
    }

    /// <summary>Intervalli per il modello: quelli troppo brevi vengono uniti al successivo.</summary>
    public static List<Interval> BuildModelIntervals(IEnumerable<Reading> readings)
    {
        var sorted = readings.OrderBy(r => r.ReadAt).ToList();
        var result = new List<Interval>();
        if (sorted.Count < 2) return result;
        var start = sorted[0];
        for (int i = 1; i < sorted.Count; i++)
        {
            var r = sorted[i];
            if (r.Value < start.Value) { start = r; continue; } // reset del contatore
            if ((r.ReadAt - start.ReadAt).TotalDays < MinIntervalDays) continue;
            result.Add(Interval.Create(start.ReadAt, r.ReadAt, r.Value - start.Value));
            start = r;
        }
        return result;
    }

    /// <summary>
    /// Stima il modello. Se <paramref name="fixedBaseTemperature"/> è null prova le temperature base
    /// 14–20 °C quando ci sono abbastanza dati e sceglie quella con l'errore minore.
    /// </summary>
    public static FittedModel? Fit(IReadOnlyList<Interval> intervals, DayContext ctx, double? fixedBaseTemperature)
    {
        if (fixedBaseTemperature is double fixedT) return FitWithBase(intervals, ctx, fixedT);

        var usable = intervals.Count(i => ctx.Features(i, DefaultBaseTemperature) is not null);
        if (usable < 10) return FitWithBase(intervals, ctx, DefaultBaseTemperature);

        FittedModel? best = null;
        double bestError = double.MaxValue;
        for (double t = 14; t <= 20.001; t += 0.5)
        {
            var m = FitWithBase(intervals, ctx, t);
            if (m is null || !m.Has(Feature.Hdd) || m.Beta[Array.IndexOf(m.Included, Feature.Hdd)] <= 0) continue;
            if (m.DailyStdError < bestError) { bestError = m.DailyStdError; best = m; }
        }
        return best ?? FitWithBase(intervals, ctx, DefaultBaseTemperature);
    }

    /// <param name="allow">Limita le variabili ammesse (es. modello "di riferimento" senza camino e split).</param>
    public static FittedModel? FitWithBase(IReadOnlyList<Interval> intervals, DayContext ctx, double baseT, Func<int, bool>? allow = null)
    {
        var rows = new List<(double[] X, double Y, double Days)>();
        foreach (var interval in intervals)
        {
            var x = ctx.Features(interval, baseT);
            if (x is null) continue;
            rows.Add((x, interval.Consumption, interval.LengthDays));
        }
        int n = rows.Count;
        if (n < MinIntervals) return null;

        var included = SelectFeatures(rows.Select(r => r.X).ToList(), intervals, ctx, baseT, n);
        if (allow is not null) included = included.Where(f => f is Feature.Days or Feature.Hdd || allow(f)).ToList();
        int p = included.Count;

        // Equazioni normali pesate: A = X'WX (+ ridge), b = X'Wy, peso = 1/giorni
        var xtwx = new double[p, p];
        var xtwy = new double[p];
        foreach (var (x, y, days) in rows)
        {
            double w = 1.0 / Math.Max(days, MinIntervalDays);
            for (int i = 0; i < p; i++)
            {
                double xi = x[included[i]];
                xtwy[i] += w * xi * y;
                for (int j = 0; j < p; j++) xtwx[i, j] += w * xi * x[included[j]];
            }
        }
        var a = (double[,])xtwx.Clone();
        for (int i = 0; i < p; i++)
            if (included[i] is not (Feature.Days or Feature.Hdd))
                a[i, i] += RidgeFactor * xtwx[i, i];

        var inv = Matrix.Invert(a);
        if (inv is null) return null;

        var beta = new double[p];
        for (int i = 0; i < p; i++)
            for (int j = 0; j < p; j++) beta[i] += inv[i, j] * xtwy[j];

        // Residui: varianza per giorno (σ² è la varianza di un giorno, perché Var(intervallo) ∝ giorni)
        double sse = 0, totalDays = 0, totalY = 0;
        var perDay = new List<(double Actual, double Predicted, double Days)>();
        foreach (var (x, y, days) in rows)
        {
            double pred = 0;
            for (int i = 0; i < p; i++) pred += beta[i] * x[included[i]];
            double w = 1.0 / Math.Max(days, MinIntervalDays);
            sse += w * (y - pred) * (y - pred);
            totalDays += days;
            totalY += y;
            perDay.Add((y / days, pred / days, days));
        }
        double sigma2 = sse / Math.Max(1, n - p);

        // Covarianza "sandwich" per lo stimatore ridge: σ² A⁻¹ X'WX A⁻¹
        var cov = Matrix.Multiply(Matrix.Multiply(inv, xtwx), inv);
        for (int i = 0; i < p; i++)
            for (int j = 0; j < p; j++) cov[i, j] *= sigma2;

        double mean = totalY / totalDays;
        double ssRes = perDay.Sum(r => r.Days * Math.Pow(r.Actual - r.Predicted, 2));
        double ssTot = perDay.Sum(r => r.Days * Math.Pow(r.Actual - mean, 2));
        double r2 = ssTot > 1e-9 ? 1 - ssRes / ssTot : 0;

        return new FittedModel
        {
            BaseTemperature = baseT,
            Included = included.ToArray(),
            Beta = beta,
            Covariance = cov,
            R2 = r2,
            Intervals = n,
            DaysCovered = totalDays,
            DailyStdError = Math.Sqrt(sigma2),
        };
    }

    /// <summary>
    /// Una variabile entra nel modello solo se ci sono abbastanza dati per stimarla:
    /// giorni "con" e "senza" e intervalli sufficienti.
    /// </summary>
    private static List<int> SelectFeatures(List<double[]> xs, IReadOnlyList<Interval> intervals, DayContext ctx, double baseT, int n)
    {
        var included = new List<int> { Feature.Days };
        if (xs.Any(x => x[Feature.Hdd] > 1e-6)) included.Add(Feature.Hdd); // in estate i gradi giorno sono tutti zero
        var days = intervals.SelectMany(i => i.Days.Select(d => d.Date)).Distinct()
            .Select(ctx.Get).Where(d => d?.TMean is not null).Select(d => d!).ToList();
        bool heating(DayInput d) => DayContext.Hdd(d.TMean!.Value, baseT) > 0;

        int Count(Func<DayInput, bool> pred) => days.Count(pred);
        bool Varies(int feature)
        {
            var values = xs.Select(x => x[feature] / Math.Max(x[Feature.Days], 1e-9)).ToList();
            return values.Max() - values.Min() > 1e-6;
        }

        if (n >= 6 && Varies(Feature.Showers)) included.Add(Feature.Showers);

        int fireDays = Count(d => d.Fireplace >= 0.5);
        int heatingNoFire = Count(d => d.Fireplace < 0.5 && heating(d));
        if (n >= 8 && fireDays >= 3 && heatingNoFire >= 3)
        {
            included.Add(Feature.Fire0);
            if (n >= 12 && fireDays >= 6) included.Add(Feature.FireLag);
        }

        int livingDays = Count(d => d.SplitLiving >= 0.5);
        int noLiving = Count(d => d.SplitLiving < 0.5 && heating(d));
        if (n >= 8 && livingDays >= 3 && noLiving >= 3)
        {
            included.Add(Feature.SplitLiving0);
            if (n >= 12 && livingDays >= 6) included.Add(Feature.SplitLivingLag);
        }

        int studyDays = Count(d => d.SplitStudy >= 0.5);
        int noStudy = Count(d => d.SplitStudy < 0.5 && heating(d));
        if (n >= 8 && studyDays >= 3 && noStudy >= 3) included.Add(Feature.SplitStudy);

        if (n >= 10 && days.Count > 0)
        {
            var sp = days.Select(d => d.SetpointAvg).ToList();
            double avg = sp.Average();
            double std = Math.Sqrt(sp.Average(v => (v - avg) * (v - avg)));
            if (std >= 0.2) included.Add(Feature.Setpoint);
        }

        // Mai più parametri di quanti i dati ne sostengano
        while (included.Count > Math.Max(2, n - 2)) included.RemoveAt(included.Count - 1);
        return included;
    }
}
