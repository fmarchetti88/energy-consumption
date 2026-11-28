using System.Globalization;

namespace Energy.Api.Domain;

public enum Verdict { Good, Bad, Neutral, Info, Warning }

public enum AdviceSource { Theory, Data }

public sealed record Advice(
    string Id,
    string Title,
    Verdict Verdict,
    string Summary,
    string Detail,
    AdviceSource Source,
    Confidence? Confidence,
    double? SavingPerHour);

/// <summary>Costo di 1 kWh di calore utile per ciascuna fonte.</summary>
public sealed record HeatCosts(double Gas, double SplitAtTemperature, double Wood, double SplitCop, double Temperature);

/// <summary>Genera consigli: prima "teorici" (prezzi e fisica), poi basati sui dati quando sono affidabili.</summary>
public static class Advisor
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>COP stimato dello split in funzione della temperatura esterna (SCOP riferito a ~7 °C).</summary>
    public static double SplitCop(double scop, double tOutside) =>
        Math.Clamp(scop * (1 + 0.03 * (tOutside - 7)), 1.8, 6.0);

    public static HeatCosts Costs(AppSettings s, double tOutside)
    {
        double cop = SplitCop(s.SplitScop, tOutside);
        return new HeatCosts(
            Gas: s.GasPricePerM3 / s.GasUsefulKwhPerM3,
            SplitAtTemperature: s.ElectricityPricePerKwh / cop,
            Wood: s.WoodPricePerKg / (s.WoodKwhPerKg * s.FireplaceEfficiency),
            SplitCop: cop,
            Temperature: tOutside);
    }

    public static List<Advice> Build(
        AppSettings s,
        FittedModel? model,
        DayContext ctx,
        DateOnly today,
        double? tToday,
        double? tTomorrow,
        DateTime? lastReadingAt,
        DateTime now)
    {
        var list = new List<Advice>();
        double tRef = tToday ?? tTomorrow ?? 8;
        var c = Costs(s, tRef);

        // Promemoria lettura
        if (lastReadingAt is null)
            list.Add(new Advice("reading", "Inserisci la prima lettura", Verdict.Info,
                "Servono almeno due letture del contatore per calcolare un consumo.",
                "Leggi il contatore ogni giorno più o meno alla stessa ora: le analisi diventano affidabili dopo 2–3 settimane.",
                AdviceSource.Theory, null, null));
        else if ((now - lastReadingAt.Value).TotalHours > 30)
        {
            int days = (int)Math.Floor((now - lastReadingAt.Value).TotalDays);
            list.Add(new Advice("reading", "Lettura del contatore", Verdict.Warning,
                $"Ultima lettura {days} giorn{(days == 1 ? "o" : "i")} fa.",
                "Nessun problema se l'hai saltata: il consumo verrà ripartito sui giorni in base alla temperatura. Più le letture sono regolari, più i consigli sono precisi.",
                AdviceSource.Theory, null, null));
        }

        // Previsione di domani
        if (model is not null && tTomorrow is double tt && ctx.Features(today.AddDays(1), model.BaseTemperature) is { } fTomorrow)
        {
            double expected = Math.Max(0, model.Predict(fTomorrow));
            list.Add(new Advice("forecast", "Domani", Verdict.Info,
                $"Con {F(tt, 1)} °C di media prevedo circa {F(expected, 1)} m³ ({Eur(expected * s.GasPricePerM3)}).",
                $"Stima del modello basata su {model.Intervals} intervalli di lettura, errore tipico ±{F(model.DailyStdError, 1)} m³/giorno.",
                AdviceSource.Data, null, null));
        }

        list.Add(SplitStudy(s, model, c));
        list.Add(SplitLiving(s, model, c));
        list.Add(Fireplace(s, model, c));
        list.Add(Setpoint(s, model));
        return list;
    }

    private static Advice SplitStudy(AppSettings s, FittedModel? model, HeatCosts c)
    {
        var effect = model?.Combine((Feature.SplitStudy, 1));
        double elCostHour = s.SplitStudyKw * s.ElectricityPricePerKwh;
        if (effect is { Confidence: not Confidence.Low })
            return FromData("splitStudy", "Split dello studio", effect, s.GasPricePerM3, elCostHour, "di elettricità",
                "Lo split dello studio non influenza il termostato: scalda lo studio e la caldaia lavora meno per quella stanza.");

        bool cheaper = c.SplitAtTemperature < c.Gas;
        double pct = (1 - c.SplitAtTemperature / c.Gas) * 100;
        return new Advice("splitStudy", "Split dello studio", cheaper ? Verdict.Good : Verdict.Bad,
            cheaper
                ? $"Conviene: con {F(c.Temperature, 0)} °C esterni il calore dello split costa il {F(Math.Abs(pct), 0)}% in meno del metano."
                : $"Non conviene: con {F(c.Temperature, 0)} °C esterni il calore dello split costa il {F(Math.Abs(pct), 0)}% in più del metano.",
            $"1 kWh di calore: metano {Eur(c.Gas, 3)}, split {Eur(c.SplitAtTemperature, 3)} (COP stimato {F(c.SplitCop, 1)}). " +
            "Lo studio è lontano dal termostato, quindi il calore dello split si somma a quello del pavimento senza spegnerlo nel resto della casa. " +
            "Registra le ore di utilizzo: dopo qualche settimana il consiglio si baserà sui tuoi consumi reali.",
            AdviceSource.Theory, null, null);
    }

    private static Advice SplitLiving(AppSettings s, FittedModel? model, HeatCosts c)
    {
        var effect = model is not null && model.Has(Feature.SplitLivingLag)
            ? model.Combine((Feature.SplitLiving0, 1), (Feature.SplitLivingLag, 1))
            : model?.Combine((Feature.SplitLiving0, 1));
        double elCostHour = s.SplitLivingKw * s.ElectricityPricePerKwh;
        if (effect is { Confidence: not Confidence.Low })
            return FromData("splitLiving", "Split della sala", effect, s.GasPricePerM3, elCostHour, "di elettricità",
                "Comprende l'effetto sul giorno successivo: il termostato è nella sala, quindi lo split può spegnere il pavimento nel resto della casa.");

        bool cheaper = c.SplitAtTemperature < c.Gas;
        return new Advice("splitLiving", "Split della sala", cheaper ? Verdict.Neutral : Verdict.Bad,
            cheaper
                ? "Il calore costa meno del metano, ma attenzione al termostato in sala."
                : "Oggi il calore dello split costa più del metano.",
            "Lo split scalda l'aria vicino al termostato: la caldaia si ferma e il resto della casa (e il massetto) si raffredda, " +
            "poi serve metano per riportarlo in temperatura. Se lo usi, orienta il flusso lontano dal termostato e preferisci brevi periodi. " +
            "Registrando le ore di utilizzo il sistema misurerà l'effetto reale, incluso il giorno dopo.",
            AdviceSource.Theory, null, null);
    }

    private static Advice Fireplace(AppSettings s, FittedModel? model, HeatCosts c)
    {
        var effect = model is not null && model.Has(Feature.FireLag)
            ? model.Combine((Feature.Fire0, 1), (Feature.FireLag, 2))
            : model?.Combine((Feature.Fire0, 1));
        double woodCostHour = s.WoodKgPerHour * s.WoodPricePerKg;
        if (effect is { Confidence: not Confidence.Low })
            return FromData("fireplace", "Camino", effect, s.GasPricePerM3, woodCostHour, "di legna",
                model!.Has(Feature.FireLag)
                    ? "Comprende i due giorni successivi all'accensione, quando il massetto raffreddato va riportato in temperatura."
                    : "Per ora misura solo il giorno dell'accensione: con più giorni di camino verrà incluso anche l'effetto sui giorni successivi.");

        bool cheaper = c.Wood < c.Gas;
        return new Advice("fireplace", "Camino", Verdict.Neutral,
            cheaper
                ? "La legna costa meno del metano, ma il termostato è nella stessa stanza: il risparmio non è garantito."
                : "Il calore della legna costa più di quello del metano.",
            $"1 kWh di calore: metano {Eur(c.Gas, 3)}, legna {Eur(c.Wood, 3)}. " +
            "Con il camino la sala si scalda, il termostato ferma il pavimento in tutta la casa e il massetto si raffredda: " +
            "nei giorni successivi la caldaia recupera. Registra le ore di camino: il sistema misurerà l'effetto netto su 3 giorni.",
            AdviceSource.Theory, null, null);
    }

    private static Advice Setpoint(AppSettings s, FittedModel? model)
    {
        var effect = model?.Combine((Feature.Setpoint, 1));
        if (effect is { Confidence: not Confidence.Low } e && e.Value > 0)
        {
            double month = e.Value * 30;
            return new Advice("setpoint", "Termostato", Verdict.Info,
                $"Ogni grado in più costa circa {F(e.Value, 2)} m³ al giorno ({Eur(month * s.GasPricePerM3)} al mese).",
                "Misurato confrontando i giorni con impostazioni diverse a parità di temperatura esterna.",
                AdviceSource.Data, e.Confidence, null);
        }
        return new Advice("setpoint", "Termostato", Verdict.Info,
            "Con il pavimento radiante l'abbassamento notturno di 1 °C fa risparmiare poco.",
            "Il massetto ha molta inerzia: di notte la casa si raffredda poco e al mattino la caldaia recupera. " +
            "Prova per 2 settimane un valore fisso (es. 19 °C giorno e notte) e registra il cambio nel diario: " +
            "il sistema confronterà i consumi a parità di gradi giorno.",
            AdviceSource.Theory, null, null);
    }

    /// <summary>Consiglio basato sui dati: effetto in m³ per ora di utilizzo (negativo = risparmio).</summary>
    private static Advice FromData(string id, string title, Effect effect, double gasPrice, double otherCostHour, string otherLabel, string note)
    {
        double gasSavedHour = -effect.Value;
        double netSaving = gasSavedHour * gasPrice - otherCostHour;
        var verdict = netSaving > 0.02 ? Verdict.Good : netSaving < -0.02 ? Verdict.Bad : Verdict.Neutral;
        string gasText = gasSavedHour >= 0
            ? $"fa risparmiare {F(gasSavedHour, 2)} m³ di metano per ora ({Eur(gasSavedHour * gasPrice)})"
            : $"fa consumare {F(-gasSavedHour, 2)} m³ di metano in più per ora ({Eur(-gasSavedHour * gasPrice)})";
        string summary = verdict switch
        {
            Verdict.Good => $"Conviene: risparmi circa {Eur(netSaving)} per ogni ora.",
            Verdict.Bad => $"Non conviene: perdi circa {Eur(-netSaving)} per ogni ora.",
            _ => "Più o meno in pari: il risparmio di metano compensa appena il costo.",
        };
        return new Advice(id, title, verdict, summary,
            $"Dai tuoi dati ogni ora di utilizzo {gasText}, contro {Eur(otherCostHour)} {otherLabel}. {note}",
            AdviceSource.Data, effect.Confidence, Math.Round(netSaving, 3));
    }

    private static string F(double v, int decimals) => v.ToString("N" + decimals, It);
    private static string Eur(double v, int decimals = 2) => "€ " + v.ToString("N" + decimals, It);
}
