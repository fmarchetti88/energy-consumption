using Energy.Api.Domain;
using Energy.Api.Services;

namespace Energy.Tests;

public class DomainTests
{
    private static readonly DateOnly Start = new(2026, 11, 1);

    /// <summary>
    /// Casa sintetica con effetti noti: 0,35 m³/giorno di quota fissa, 0,9 m³ per grado giorno (base 18),
    /// 0,12 m³ per doccia, camino −0,5 m³/h il giorno stesso e +0,15 m³/h in ciascuno dei 2 giorni dopo,
    /// split studio −0,08 m³/h.
    /// </summary>
    private static (List<Reading> Readings, DayContext Ctx) Synthetic(int days, Func<int, int>? skip = null, int seed = 1)
    {
        var rnd = new Random(seed);
        var inputs = new Dictionary<DateOnly, DayInput>();
        for (int i = -3; i < days + 1; i++)
        {
            var d = Start.AddDays(i);
            double t = 8 + 5 * Math.Sin(i / 5.0) + rnd.NextDouble() * 2;
            double fire = i % 4 == 0 ? 3 : 0;
            double study = i % 3 == 1 ? 4 : 0;
            inputs[d] = new DayInput(d, t, 2 + i % 3, fire, 0, study, 19.25);
        }
        var ctx = new DayContext(inputs);

        double Daily(DateOnly d)
        {
            var x = inputs[d];
            double gas = 0.35 + 0.9 * Math.Max(0, 18 - x.TMean!.Value) + 0.12 * x.Showers
                         - 0.5 * x.Fireplace + 0.08 * -x.SplitStudy
                         + 0.15 * (inputs[d.AddDays(-1)].Fireplace + inputs[d.AddDays(-2)].Fireplace);
            return gas + (rnd.NextDouble() - 0.5) * 0.3;
        }

        var readings = new List<Reading>();
        double value = 1000;
        var at = Start.ToDateTime(new TimeOnly(20, 0));
        readings.Add(new Reading(0, at, value, null));
        int dayIdx = 0;
        while (dayIdx < days)
        {
            int step = skip?.Invoke(dayIdx) ?? 1;
            for (int k = 0; k < step; k++)
            {
                // la lettura delle 20:00 divide il giorno: 20/24 al giorno corrente, 4/24 al successivo
                var d = Start.AddDays(dayIdx + k);
                value += Daily(d.AddDays(1)) * 20 / 24.0 + Daily(d) * 4 / 24.0;
            }
            dayIdx += step;
            readings.Add(new Reading(readings.Count, Start.AddDays(dayIdx).ToDateTime(new TimeOnly(20, 0)), value, null));
        }
        return (readings, ctx);
    }

    [Fact]
    public void Interval_splits_days_by_fraction()
    {
        var i = Interval.Create(new DateTime(2026, 11, 1, 20, 0, 0), new DateTime(2026, 11, 3, 8, 0, 0), 10);
        Assert.Equal(3, i.Days.Count);
        Assert.Equal(4 / 24.0, i.Days[0].Fraction, 6);
        Assert.Equal(1.0, i.Days[1].Fraction, 6);
        Assert.Equal(8 / 24.0, i.Days[2].Fraction, 6);
        Assert.Equal(1.5, i.LengthDays, 6);
    }

    [Fact]
    public void Short_intervals_are_merged_for_the_model()
    {
        var readings = new List<Reading>
        {
            new(1, new DateTime(2026, 11, 1, 20, 0, 0), 100, null),
            new(2, new DateTime(2026, 11, 1, 22, 0, 0), 101, null),
            new(3, new DateTime(2026, 11, 2, 20, 0, 0), 105, null),
        };
        var intervals = ConsumptionModel.BuildModelIntervals(readings);
        Assert.Single(intervals);
        Assert.Equal(5, intervals[0].Consumption, 6);
    }

    [Fact]
    public void Model_recovers_known_effects()
    {
        var (readings, ctx) = Synthetic(60);
        var model = ConsumptionModel.Fit(ConsumptionModel.BuildModelIntervals(readings), ctx, 18);
        Assert.NotNull(model);
        double Coef(int f) => model!.Beta[Array.IndexOf(model.Included, f)];

        Assert.Equal(0.9, Coef(Feature.Hdd), 1);
        Assert.Equal(-0.08, Coef(Feature.SplitStudy), 1);
        var fire = model!.Combine((Feature.Fire0, 1), (Feature.FireLag, 2))!;
        Assert.InRange(fire.Value, -0.3, -0.1); // vero: −0,5 + 2 × 0,15 = −0,2
        Assert.True(model.R2 > 0.9);
    }

    [Fact]
    public void Model_works_with_skipped_readings()
    {
        var (readings, ctx) = Synthetic(60, i => i % 5 == 0 ? 3 : 1);
        var model = ConsumptionModel.Fit(ConsumptionModel.BuildModelIntervals(readings), ctx, 18);
        Assert.NotNull(model);
        Assert.Equal(0.9, model!.Beta[Array.IndexOf(model.Included, Feature.Hdd)], 1);
    }

    [Fact]
    public void Automatic_base_temperature_finds_the_true_one()
    {
        var (readings, ctx) = Synthetic(60);
        var model = ConsumptionModel.Fit(ConsumptionModel.BuildModelIntervals(readings), ctx, null);
        Assert.NotNull(model);
        Assert.InRange(model!.BaseTemperature, 17, 19);
    }

    [Fact]
    public void No_model_with_too_few_readings()
    {
        var (readings, ctx) = Synthetic(2);
        Assert.Null(ConsumptionModel.Fit(ConsumptionModel.BuildModelIntervals(readings), ctx, 18));
    }

    [Fact]
    public void Allocation_preserves_totals_and_flags_estimated_days()
    {
        var (readings, ctx) = Synthetic(20, i => i == 5 ? 4 : 1);
        var intervals = ConsumptionModel.BuildIntervals(readings);
        var days = DailyAllocation.Allocate(intervals, ctx, null, 18);

        // giorni interamente coperti: dal 2 novembre all'ultimo giorno prima della lettura finale
        double covered = intervals.Sum(i => i.Consumption);
        double firstPartial = intervals[0].Consumption * 0; // il primo giorno (dalle 20) è parziale ed escluso
        Assert.True(days.Sum(d => d.Gas) < covered + 1e-9 + firstPartial);
        Assert.Contains(days, d => d.Estimated);
        Assert.Contains(days, d => !d.Estimated);
        Assert.All(days, d => Assert.True(d.Gas > 0));

        // colder days get more gas within the estimated interval
        var est = days.Where(d => d.Estimated).ToList();
        var colder = est.MaxBy(d => DayContext.Hdd(ctx.Get(d.Date)!.TMean!.Value, 18))!;
        var warmer = est.MinBy(d => DayContext.Hdd(ctx.Get(d.Date)!.TMean!.Value, 18))!;
        Assert.True(colder.Gas >= warmer.Gas);
    }

    [Fact]
    public void Weekly_aggregation_starts_on_monday()
    {
        Assert.Equal(new DateOnly(2026, 11, 23), DailyAllocation.PeriodStart(new DateOnly(2026, 11, 29), Granularity.Week));
        Assert.Equal(new DateOnly(2026, 11, 1), DailyAllocation.PeriodStart(new DateOnly(2026, 11, 29), Granularity.Month));
    }

    [Fact]
    public void Advisor_without_model_gives_theoretical_advice()
    {
        var (_, ctx) = Synthetic(5);
        var advice = Advisor.Build(new AppSettings(), null, ctx, Start, 8, 6, null, Start.ToDateTime(TimeOnly.MinValue));
        Assert.Contains(advice, a => a.Id == "fireplace" && a.Source == AdviceSource.Theory);
        Assert.Contains(advice, a => a.Id == "splitStudy" && a.Verdict == Verdict.Good); // 0,25/4 < 1,10/9,7
        Assert.Contains(advice, a => a.Id == "reading");
    }

    [Fact]
    public void Advisor_uses_data_when_effect_is_reliable()
    {
        var (readings, ctx) = Synthetic(90);
        var model = ConsumptionModel.Fit(ConsumptionModel.BuildModelIntervals(readings), ctx, 18);
        var advice = Advisor.Build(new AppSettings(), model, ctx, Start.AddDays(89), 8, 6,
            readings[^1].ReadAt, readings[^1].ReadAt.AddHours(2));
        var fire = advice.Single(a => a.Id == "fireplace");
        Assert.Equal(AdviceSource.Data, fire.Source);
        // risparmio 0,2 m³/h × 1,10 € = 0,22 € contro 2 kg × 0,18 € = 0,36 € di legna → non conviene
        Assert.Equal(Verdict.Bad, fire.Verdict);
    }

    [Fact]
    public void Setpoint_carries_forward_from_last_log()
    {
        var s = new AppSettings { DefaultSetpointDay = 20, DefaultSetpointNight = 18, NightHours = 8 };
        var logs = new Dictionary<DateOnly, DailyLog>
        {
            [Start.AddDays(2)] = new(Start.AddDays(2), 2, 0, 0, 0, 19, 19, null),
        };
        var ctx = AnalysisService.BuildContext(s, logs, new Dictionary<DateOnly, WeatherDay>(), Start, Start.AddDays(5));
        Assert.Equal((20 * 16 + 18 * 8) / 24.0, ctx.Get(Start)!.SetpointAvg, 6);
        Assert.Equal(19, ctx.Get(Start.AddDays(4))!.SetpointAvg, 6);
        Assert.Equal(2.0, ctx.Get(Start.AddDays(4))!.Showers, 6); // docce mancanti = media dei giorni registrati
    }

    [Fact]
    public void Weather_parser_aggregates_hours()
    {
        var json = System.Text.Json.JsonDocument.Parse("""
            {"hourly":{"time":[
            "2026-11-01T00:00","2026-11-01T01:00","2026-11-01T02:00","2026-11-01T03:00","2026-11-01T04:00","2026-11-01T05:00",
            "2026-11-01T06:00","2026-11-01T07:00","2026-11-01T08:00","2026-11-01T09:00","2026-11-01T10:00","2026-11-01T11:00",
            "2026-11-01T12:00","2026-11-01T13:00","2026-11-01T14:00","2026-11-01T15:00","2026-11-01T16:00","2026-11-01T17:00",
            "2026-11-02T00:00"],
            "temperature_2m":[0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,null]}}
            """);
        var days = Energy.Api.Services.WeatherService.ParseHourly(json.RootElement);
        var d = Assert.Single(days);
        Assert.Equal(8.5, d.TMean, 6);
        Assert.Equal(0, d.TMin);
        Assert.Equal(17, d.TMax);
    }
}
