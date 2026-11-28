namespace Energy.Api.Domain;

/// <summary>Lettura del contatore (valore cumulativo in m³) in ora locale.</summary>
public sealed record Reading(long Id, DateTime ReadAt, double Value, string? Note);

/// <summary>Diario giornaliero dei comportamenti che influenzano il consumo.</summary>
public sealed record DailyLog(
    DateOnly Date,
    int Showers,
    double FireplaceHours,
    double SplitLivingHours,
    double SplitStudyHours,
    double? SetpointDay,
    double? SetpointNight,
    string? Note);

/// <summary>Temperature giornaliere (ricavate dai dati orari).</summary>
public sealed record WeatherDay(DateOnly Date, double TMean, double TMin, double TMax);

/// <summary>Tutto ciò che serve al modello per un singolo giorno.</summary>
public sealed record DayInput(
    DateOnly Date,
    double? TMean,
    double Showers,
    double Fireplace,
    double SplitLiving,
    double SplitStudy,
    double SetpointAvg);

/// <summary>Parametri configurabili dall'utente.</summary>
public sealed record AppSettings
{
    public double GasPricePerM3 { get; init; } = 1.10;
    public double ElectricityPricePerKwh { get; init; } = 0.25;
    public double WoodPricePerKg { get; init; } = 0.18;
    public double WoodKgPerHour { get; init; } = 2.0;
    public double WoodKwhPerKg { get; init; } = 4.0;
    public double FireplaceEfficiency { get; init; } = 0.75;
    /// <summary>kWh di calore utile per m³ di metano (PCI ~9,9 × rendimento caldaia a condensazione).</summary>
    public double GasUsefulKwhPerM3 { get; init; } = 9.7;
    public double SplitScop { get; init; } = 4.0;
    /// <summary>Assorbimento elettrico medio (kW) quando lo split è acceso.</summary>
    public double SplitLivingKw { get; init; } = 0.6;
    public double SplitStudyKw { get; init; } = 0.4;
    public double HouseAreaM2 { get; init; } = 110;
    public double Latitude { get; init; } = 43.7636;
    public double Longitude { get; init; } = 13.0717;
    public string LocationName { get; init; } = "San Costanzo (PU)";
    /// <summary>Temperatura base dei gradi giorno; null = scelta automatica.</summary>
    public double? BaseTemperature { get; init; }
    public double DefaultSetpointDay { get; init; } = 19.5;
    public double DefaultSetpointNight { get; init; } = 18.5;
    public double NightHours { get; init; } = 8;
}
