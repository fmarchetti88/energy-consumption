using Energy.Api.Domain;

namespace Energy.Api.Api;

public sealed record LoginRequest(string Username, string Password);
public sealed record LoginResponse(string Token, DateTime ExpiresAt, string Username);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ReadingRequest(DateTime ReadAt, double Value, string? Note);

/// <summary>Lettura con il consumo rispetto alla lettura precedente.</summary>
public sealed record ReadingDto(long Id, DateTime ReadAt, double Value, string? Note, double? Delta, double? Days, double? PerDay);

public sealed record DailyLogRequest(
    int Showers,
    double FireplaceHours,
    double SplitLivingHours,
    double SplitStudyHours,
    double? SetpointDay,
    double? SetpointNight,
    string? Note);

public sealed record DailyLogDto(
    DateOnly Date,
    int Showers,
    double FireplaceHours,
    double SplitLivingHours,
    double SplitStudyHours,
    double? SetpointDay,
    double? SetpointNight,
    string? Note)
{
    public static DailyLogDto From(DailyLog l) => new(l.Date, l.Showers, l.FireplaceHours, l.SplitLivingHours,
        l.SplitStudyHours, l.SetpointDay, l.SetpointNight, l.Note);
}

/// <summary>Inserimento rapido: lettura (opzionale) + diario del giorno.</summary>
public sealed record EntryRequest(
    DateOnly Date,
    DateTime? ReadAt,
    double? Value,
    int Showers,
    double FireplaceHours,
    double SplitLivingHours,
    double SplitStudyHours,
    double? SetpointDay,
    double? SetpointNight,
    string? Note);

public sealed record EntryResponse(ReadingDto? Reading, DailyLogDto Log, IntervalDto? Interval);

public sealed record IntervalDto(
    DateTime From,
    DateTime To,
    double Days,
    double Gas,
    double PerDay,
    double? ExpectedPerDay,
    double? DeltaVsExpectedPct,
    double? PreviousPerDay,
    double? TMean,
    double Cost);

public sealed record WeatherDto(DateOnly Date, double TMean, double TMin, double TMax, double? ExpectedGas);

public sealed record DaySeriesDto(
    DateOnly Date,
    double Gas,
    double? Expected,
    bool Estimated,
    double? TMean,
    double Hdd,
    double Showers,
    double Fireplace,
    double SplitLiving,
    double SplitStudy);

public sealed record TotalsDto(double Gas, double Cost, double Hdd, double? GasPerHdd, int Days, double? ExpectedGas);

public sealed record ModelSummaryDto(bool Available, int Intervals, double DaysCovered, double? R2, double BaseTemperature, int ReadingsNeeded);

public sealed record DashboardDto(
    ReadingDto? LastReading,
    IntervalDto? LastInterval,
    WeatherDto? Today,
    IReadOnlyList<WeatherDto> Forecast,
    TotalsDto ThisMonth,
    TotalsDto Last30Days,
    TotalsDto Season,
    IReadOnlyList<DaySeriesDto> Recent,
    IReadOnlyList<Advice> Advice,
    ModelSummaryDto Model,
    DailyLogDto? TodayLog,
    DateTime Now);

public sealed record ConsumptionDto(Granularity Granularity, IReadOnlyList<PeriodConsumption> Periods, TotalsDto Totals);

public sealed record EffectDto(string Key, string Title, string Description, double? Value, double? StdError, Confidence? Confidence, double? NetEurPerHour, int DaysWithUsage);

public sealed record ResidualGroupDto(string Label, double? AvgResidual, int Days);

public sealed record SignaturePointDto(DateOnly Date, double TMean, double Gas, bool Estimated, bool Fireplace, bool Split);
public sealed record SignatureLineDto(double T, double Gas);

public sealed record HeatCostPointDto(double T, double Gas, double Split, double Wood);

public sealed record AnalysisDto(
    ModelSummaryDto Model,
    IReadOnlyList<Coefficient> Coefficients,
    double? GasPerHdd,
    double? GasPerHddPer100M2,
    double? BaseloadPerDay,
    double? GasPerShower,
    double? DailyStdError,
    IReadOnlyList<EffectDto> Effects,
    IReadOnlyList<ResidualGroupDto> FireplaceTimeline,
    IReadOnlyList<ResidualGroupDto> SplitLivingTimeline,
    IReadOnlyList<SignaturePointDto> Signature,
    IReadOnlyList<SignatureLineDto> SignatureLine,
    IReadOnlyList<HeatCostPointDto> HeatCosts,
    IReadOnlyList<PeriodConsumption> Months);
