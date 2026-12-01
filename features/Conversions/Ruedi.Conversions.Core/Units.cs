using UnitsNet.Units;

namespace Ruedi.Conversions.Core;

/// <summary>
/// One unit the converter knows: the UnitsNet unit it stands for (which also says what it measures) and how users
/// write it.
/// </summary>
/// <param name="Value">The UnitsNet unit, e.g. <see cref="LengthUnit.Kilometer"/>; its enum type is the quantity.</param>
/// <param name="Symbol">How results show it: "km".</param>
/// <param name="Symbols">Further abbreviations, matched case-sensitively ("MB" isn't "mb").</param>
/// <param name="Names">Words for it in English and German, matched ignoring case: "kilometers", "Kilometer".</param>
public sealed record Unit(Enum Value, string Symbol, IReadOnlyList<string> Symbols, IReadOnlyList<string> Names)
{
    /// <summary>Length, mass, …: units of the same quantity convert into each other, others don't.</summary>
    public Type Quantity => Value.GetType();
}

/// <summary>
/// The units the converter knows, and how a unit written in a query is found. Curated rather than UnitsNet's own
/// parser: that one knows no names ("miles", "Liter"), and its abbreviations are ambiguous ("m" is also a minute and
/// Mach, "h" a hand, "t" a teaspoon). Here every way of writing a unit means exactly one unit, and where usage differs
/// one meaning is picked: "gal", "qt", "pt" are US units, "m" is always meters, "kB" and "KB" are 1000 bytes ("KiB"
/// is 1024).
/// </summary>
public static class Units
{
    private static Unit U(Enum value, string symbol, string[] symbols, params string[] names) => new(value, symbol, symbols, names);

    public static readonly IReadOnlyList<Unit> All =
    [
        // Length
        U(LengthUnit.Micrometer, "µm", ["um", "μm"], "micrometer", "micrometers", "micrometre", "micrometres", "Mikrometer"),
        U(LengthUnit.Millimeter, "mm", [], "millimeter", "millimeters", "millimetre", "millimetres"),
        U(LengthUnit.Centimeter, "cm", [], "centimeter", "centimeters", "centimetre", "centimetres", "Zentimeter"),
        U(LengthUnit.Decimeter, "dm", [], "decimeter", "decimeters", "decimetre", "decimetres", "Dezimeter"),
        U(LengthUnit.Meter, "m", [], "meter", "meters", "metre", "metres"),
        U(LengthUnit.Kilometer, "km", [], "kilometer", "kilometers", "kilometre", "kilometres"),
        U(LengthUnit.Inch, "in", ["\""], "inch", "inches", "Zoll"),
        U(LengthUnit.Foot, "ft", [], "foot", "feet", "Fuss", "Fuß"),
        U(LengthUnit.Yard, "yd", [], "yard", "yards"),
        U(LengthUnit.Mile, "mi", [], "mile", "miles", "Meile", "Meilen"),
        U(LengthUnit.NauticalMile, "nmi", [], "nautical mile", "nautical miles", "Seemeile", "Seemeilen"),

        // Mass
        U(MassUnit.Milligram, "mg", [], "milligram", "milligrams", "Milligramm"),
        U(MassUnit.Gram, "g", [], "gram", "grams", "gramme", "grammes", "Gramm"),
        U(MassUnit.Kilogram, "kg", [], "kilogram", "kilograms", "kilo", "kilos", "Kilogramm"),
        U(MassUnit.Tonne, "t", [], "tonne", "tonnes", "metric ton", "metric tons", "Tonnen"),
        U(MassUnit.Ounce, "oz", [], "ounce", "ounces", "Unze", "Unzen"),
        U(MassUnit.Pound, "lb", ["lbs"], "pound", "pounds"), // not "Pfund": that's 500 g in German
        U(MassUnit.Stone, "st", [], "stone", "stones"),

        // Volume
        U(VolumeUnit.Milliliter, "ml", ["mL"], "milliliter", "milliliters", "millilitre", "millilitres"),
        U(VolumeUnit.Centiliter, "cl", ["cL"], "centiliter", "centiliters", "centilitre", "centilitres", "Zentiliter"),
        U(VolumeUnit.Deciliter, "dl", ["dL"], "deciliter", "deciliters", "decilitre", "decilitres", "Deziliter"),
        U(VolumeUnit.Liter, "l", ["L"], "liter", "liters", "litre", "litres"),
        U(VolumeUnit.CubicCentimeter, "cm³", ["cm3", "ccm"], "cubic centimeter", "cubic centimeters", "Kubikzentimeter"),
        U(VolumeUnit.CubicMeter, "m³", ["m3"], "cubic meter", "cubic meters", "cubic metre", "cubic metres", "Kubikmeter"),
        U(VolumeUnit.UsGallon, "gal", [], "gallon", "gallons", "Gallone", "Gallonen"),
        U(VolumeUnit.UsQuart, "qt", [], "quart", "quarts"),
        U(VolumeUnit.UsPint, "pt", [], "pint", "pints"),

        // Area
        U(AreaUnit.SquareMillimeter, "mm²", ["mm2"], "square millimeter", "square millimeters", "Quadratmillimeter"),
        U(AreaUnit.SquareCentimeter, "cm²", ["cm2"], "square centimeter", "square centimeters", "Quadratzentimeter"),
        U(AreaUnit.SquareMeter, "m²", ["m2", "sqm"], "square meter", "square meters", "square metre", "square metres", "Quadratmeter"),
        U(AreaUnit.SquareKilometer, "km²", ["km2"], "square kilometer", "square kilometers", "Quadratkilometer"),
        U(AreaUnit.Hectare, "ha", [], "hectare", "hectares", "Hektar"),
        U(AreaUnit.Acre, "ac", [], "acre", "acres"),
        U(AreaUnit.SquareFoot, "ft²", ["ft2", "sqft", "sq ft"], "square foot", "square feet"),
        U(AreaUnit.SquareMile, "mi²", ["mi2", "sq mi"], "square mile", "square miles", "Quadratmeile", "Quadratmeilen"),

        // Temperature
        U(TemperatureUnit.DegreeCelsius, "°C", ["C", "℃"], "celsius", "degree celsius", "degrees celsius", "Grad Celsius"),
        U(TemperatureUnit.DegreeFahrenheit, "°F", ["F", "℉"], "fahrenheit", "degree fahrenheit", "degrees fahrenheit", "Grad Fahrenheit"),
        U(TemperatureUnit.Kelvin, "K", [], "kelvin"),

        // Speed
        U(SpeedUnit.KilometerPerHour, "km/h", ["kmh", "kph"], "kilometers per hour", "kilometres per hour", "Stundenkilometer"),
        U(SpeedUnit.MeterPerSecond, "m/s", [], "meters per second", "metres per second", "Meter pro Sekunde"),
        U(SpeedUnit.MilePerHour, "mph", [], "miles per hour", "Meilen pro Stunde"),
        U(SpeedUnit.Knot, "kn", ["kt"], "knot", "knots", "Knoten"),

        // Time
        U(DurationUnit.Millisecond, "ms", [], "millisecond", "milliseconds", "Millisekunde", "Millisekunden"),
        U(DurationUnit.Second, "s", ["sec"], "second", "seconds", "Sekunde", "Sekunden"),
        U(DurationUnit.Minute, "min", [], "minute", "minutes", "Minuten"),
        U(DurationUnit.Hour, "h", ["hr", "hrs"], "hour", "hours", "Stunde", "Stunden"),
        U(DurationUnit.Day, "d", [], "day", "days", "Tag", "Tage", "Tagen"),
        U(DurationUnit.Week, "wk", [], "week", "weeks", "Woche", "Wochen"),

        // Data
        U(InformationUnit.Bit, "bit", ["b"], "bits"),
        U(InformationUnit.Byte, "B", [], "byte", "bytes"),
        U(InformationUnit.Kilobyte, "kB", ["KB"], "kilobyte", "kilobytes"),
        U(InformationUnit.Megabyte, "MB", [], "megabyte", "megabytes"),
        U(InformationUnit.Gigabyte, "GB", [], "gigabyte", "gigabytes"),
        U(InformationUnit.Terabyte, "TB", [], "terabyte", "terabytes"),
        U(InformationUnit.Kibibyte, "KiB", [], "kibibyte", "kibibytes"),
        U(InformationUnit.Mebibyte, "MiB", [], "mebibyte", "mebibytes"),
        U(InformationUnit.Gibibyte, "GiB", [], "gibibyte", "gibibytes"),
        U(InformationUnit.Tebibyte, "TiB", [], "tebibyte", "tebibytes"),
        U(InformationUnit.Kilobit, "kbit", [], "kilobit", "kilobits"),
        U(InformationUnit.Megabit, "Mbit", [], "megabit", "megabits"),
        U(InformationUnit.Gigabit, "Gbit", [], "gigabit", "gigabits"),
    ];

    // A unit's symbol is also one of its names when it's a word ("bit"), so symbols win: they're case-sensitive.
    private static readonly Dictionary<string, Unit> BySymbol = All
        .SelectMany(u => u.Symbols.Prepend(u.Symbol).Select(s => (Key: s, Unit: u)))
        .ToDictionary(x => x.Key, x => x.Unit, StringComparer.Ordinal);

    private static readonly Dictionary<string, Unit> ByName = All
        .SelectMany(u => u.Names.Select(n => (Key: n, Unit: u)))
        .ToDictionary(x => x.Key, x => x.Unit, StringComparer.OrdinalIgnoreCase);

    /// <summary>The unit written as <paramref name="text"/> ("km", "Kilometer", "square  feet"), or null.</summary>
    public static Unit? Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return BySymbol.GetValueOrDefault(key) ?? ByName.GetValueOrDefault(key);
    }
}
