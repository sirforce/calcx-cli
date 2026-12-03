using System.Globalization;
using CalcX.Core;

namespace CalcX;

public enum UnitCategory
{
    Length,
    Area,
    Volume,
    Mass,
    Time,
    Speed,
    Flow,
    Force,
    Torque,
    Pressure,
    Energy,
    Power,
    Density,
    Frequency,
    Data,
    Temperature,
    TemperatureDifference,
    Angle,
}

/// <summary>A unit; multiply by Factor to get the category's base unit (unused for temperature).</summary>
public sealed record Unit(string Name, UnitCategory Category, double Factor, IReadOnlyList<string> Aliases);

/// <summary>
/// Unit definitions, with exact factors where definitions exist (international yard and pound, US customary
/// volume, conventional water and mercury columns, standard gravity) and values from NIST SP 811 / CODATA otherwise.
///
/// Matching: names and aliases of three or more characters ignore case (KILOMETERS, kwh, gib). One- and
/// two-character symbols must match exactly, because case is meaning there (Mm is megametre, mm millimetre;
/// MB megabytes, Mb megabits). A symbol that matches only in another case is an error with suggestions,
/// never a silent guess.
/// </summary>
public static class Units
{
    private const double Inch = 0.0254;
    private const double Foot = 12 * Inch;
    private const double Mile = 5280 * Foot;
    private const double Gallon = 231 * Inch * Inch * Inch * 1000; // US liquid gallon in litres, exactly
    private const double Pound = 0.45359237;
    private const double G0 = 9.80665;
    private const double PoundForce = Pound * G0;
    private const double Day = 86_400;
    private const double Year = 365.2425 * Day; // Gregorian average year
    private const double Btu = 1055.05585262; // International Table BTU
    private const double MmHg = 133.322387415; // conventional: 13595.1 kg/m³ × g0 × 1 mm

    private static Unit U(UnitCategory c, string name, double factor, params string[] aliases) => new(name, c, factor, aliases);

    public static readonly IReadOnlyList<Unit> All =
    [
        // Length (base: metre)
        U(UnitCategory.Length, "meter", 1, "m", "meters", "metre", "metres"),
        U(UnitCategory.Length, "kilometer", 1000, "km", "kilometers", "kilometre", "kilometres"),
        U(UnitCategory.Length, "megameter", 1e6, "Mm", "megameters", "megametre"),
        U(UnitCategory.Length, "centimeter", 0.01, "cm", "centimeters", "centimetre", "centimetres"),
        U(UnitCategory.Length, "millimeter", 0.001, "mm", "millimeters", "millimetre", "millimetres"),
        U(UnitCategory.Length, "micrometer", 1e-6, "um", "µm", "micron", "microns"),
        U(UnitCategory.Length, "nanometer", 1e-9, "nm", "nanometers", "nanometre"),
        U(UnitCategory.Length, "inch", Inch, "in", "inches"),
        U(UnitCategory.Length, "mil", Inch / 1000, "thou", "mils"),
        U(UnitCategory.Length, "foot", Foot, "ft", "feet"),
        U(UnitCategory.Length, "yard", 3 * Foot, "yd", "yards"),
        U(UnitCategory.Length, "mile", Mile, "mi", "miles"),
        U(UnitCategory.Length, "nauticalmile", 1852, "NM", "nmi", "nauticalmiles"),
        U(UnitCategory.Length, "astronomicalunit", 149_597_870_700, "au", "AU"),
        U(UnitCategory.Length, "lightyear", 9_460_730_472_580_800, "ly", "lightyears"),
        U(UnitCategory.Length, "parsec", 3.0856775814913673e16, "pc", "parsecs"),

        // Area (base: m²)
        U(UnitCategory.Area, "sqmeter", 1, "m2", "m²", "sqm"),
        U(UnitCategory.Area, "sqkilometer", 1e6, "km2", "km²", "sqkm"),
        U(UnitCategory.Area, "sqcentimeter", 1e-4, "cm2", "cm²"),
        U(UnitCategory.Area, "sqmillimeter", 1e-6, "mm2", "mm²"),
        U(UnitCategory.Area, "sqfoot", Foot * Foot, "ft2", "ft²", "sqft"),
        U(UnitCategory.Area, "sqinch", Inch * Inch, "in2", "in²", "sqin"),
        U(UnitCategory.Area, "sqyard", 9 * Foot * Foot, "yd2", "yd²", "sqyd"),
        U(UnitCategory.Area, "sqmile", Mile * Mile, "mi2", "mi²", "sqmi"),
        U(UnitCategory.Area, "acre", 43560 * Foot * Foot, "acres", "ac"),
        U(UnitCategory.Area, "hectare", 10_000, "ha", "hectares"),

        // Volume (base: litre)
        U(UnitCategory.Volume, "liter", 1, "l", "L", "liters", "litre", "litres"),
        U(UnitCategory.Volume, "milliliter", 0.001, "ml", "mL", "cc", "cm3", "cm³", "milliliters", "millilitre", "millilitres"),
        U(UnitCategory.Volume, "deciliter", 0.1, "dl", "dL", "deciliters", "decilitre"),
        U(UnitCategory.Volume, "microliter", 1e-6, "ul", "uL", "µL", "microliters"),
        U(UnitCategory.Volume, "cubicmeter", 1000, "m3", "m³"),
        U(UnitCategory.Volume, "gallon", Gallon, "gal", "gallons", "usgal"),
        U(UnitCategory.Volume, "quart", Gallon / 4, "qt", "quarts"),
        U(UnitCategory.Volume, "pint", Gallon / 8, "pt", "pints"),
        U(UnitCategory.Volume, "cup", Gallon / 16, "cups"),
        U(UnitCategory.Volume, "fluidounce", Gallon / 128, "floz", "fl_oz", "fluid_ounce", "fluidounces"),
        U(UnitCategory.Volume, "tablespoon", Gallon / 256, "tbsp", "tablespoons"),
        U(UnitCategory.Volume, "teaspoon", Gallon / 768, "tsp", "teaspoons"),
        U(UnitCategory.Volume, "cubicinch", Inch * Inch * Inch * 1000, "in3", "in³"),
        U(UnitCategory.Volume, "cubicfoot", Foot * Foot * Foot * 1000, "ft3", "ft³", "cuft"),
        U(UnitCategory.Volume, "cubicyard", 27 * Foot * Foot * Foot * 1000, "yd3", "yd³"),
        U(UnitCategory.Volume, "imperialgallon", 4.54609, "impgal", "ukgal"),
        U(UnitCategory.Volume, "barrel", 42 * Gallon, "bbl", "barrels"),

        // Mass (base: kilogram)
        U(UnitCategory.Mass, "kilogram", 1, "kg", "kilograms"),
        U(UnitCategory.Mass, "gram", 0.001, "g", "grams"),
        U(UnitCategory.Mass, "milligram", 1e-6, "mg", "milligrams"),
        U(UnitCategory.Mass, "microgram", 1e-9, "ug", "µg", "mcg", "micrograms"),
        U(UnitCategory.Mass, "nanogram", 1e-12, "ng", "nanograms"),
        U(UnitCategory.Mass, "tonne", 1000, "t", "Mg", "tonnes", "metricton", "megagram"),
        U(UnitCategory.Mass, "pound", Pound, "lb", "lbs", "lbm", "pounds"),
        U(UnitCategory.Mass, "ounce", Pound / 16, "oz", "ounces"),
        U(UnitCategory.Mass, "stone", Pound * 14, "st", "stones"),
        U(UnitCategory.Mass, "ton", Pound * 2000, "tons", "shortton", "uston"),
        U(UnitCategory.Mass, "longton", Pound * 2240, "ukton"),
        U(UnitCategory.Mass, "slug", PoundForce / Foot, "slugs"),

        // Time (base: second)
        U(UnitCategory.Time, "nanosecond", 1e-9, "ns", "nanoseconds"),
        U(UnitCategory.Time, "microsecond", 1e-6, "us", "µs", "microseconds"),
        U(UnitCategory.Time, "millisecond", 0.001, "ms", "milliseconds"),
        U(UnitCategory.Time, "second", 1, "s", "sec", "secs", "seconds"),
        U(UnitCategory.Time, "minute", 60, "min", "mins", "minutes"),
        U(UnitCategory.Time, "hour", 3600, "h", "hr", "hrs", "hours"),
        U(UnitCategory.Time, "day", Day, "d", "days"),
        U(UnitCategory.Time, "week", 7 * Day, "wk", "weeks"),
        U(UnitCategory.Time, "month", Year / 12, "mo", "months"),
        U(UnitCategory.Time, "year", Year, "yr", "years"),
        U(UnitCategory.Time, "commonyear", 365 * Day, "year365"),
        U(UnitCategory.Time, "julianyear", 365.25 * Day, "year365.25"),

        // Speed (base: m/s)
        U(UnitCategory.Speed, "mps", 1, "m/s"),
        U(UnitCategory.Speed, "kps", 1000, "km/s"),
        U(UnitCategory.Speed, "kph", 1000.0 / 3600, "km/h", "kmh", "kmph"),
        U(UnitCategory.Speed, "mph", Mile / 3600, "mi/h"),
        U(UnitCategory.Speed, "knot", 1852.0 / 3600, "kn", "kt", "kts", "knots"),
        U(UnitCategory.Speed, "fps", Foot, "ft/s"),
        U(UnitCategory.Speed, "fpm", Foot / 60, "ft/min"),

        // Volumetric flow (base: m³/s)
        U(UnitCategory.Flow, "m3/s", 1, "cms", "cumecs"),
        U(UnitCategory.Flow, "m3/h", 1.0 / 3600, "cmh", "m3/hr"),
        U(UnitCategory.Flow, "m3/min", 1.0 / 60, "cmm"),
        U(UnitCategory.Flow, "mgd", Gallon / 1000 * 1e6 / 86400, "MGD"), // million US gallons per day
        U(UnitCategory.Flow, "l/s", 0.001, "L/s", "lps"),
        U(UnitCategory.Flow, "l/min", 0.001 / 60, "L/min", "lpm"),
        U(UnitCategory.Flow, "cfm", Foot * Foot * Foot / 60, "ft3/min"),
        U(UnitCategory.Flow, "cfs", Foot * Foot * Foot, "ft3/s"),
        U(UnitCategory.Flow, "gpm", Gallon / 1000 / 60, "gal/min"),
        U(UnitCategory.Flow, "gph", Gallon / 1000 / 3600, "gal/h"),

        // Force (base: newton)
        U(UnitCategory.Force, "millinewton", 1e-3, "mN", "millinewtons"),
        U(UnitCategory.Force, "newton", 1, "N", "newtons"),
        U(UnitCategory.Force, "kilonewton", 1000, "kN", "kilonewtons"),
        U(UnitCategory.Force, "meganewton", 1e6, "MN", "meganewtons"),
        U(UnitCategory.Force, "dyne", 1e-5, "dyn", "dynes"),
        U(UnitCategory.Force, "poundforce", PoundForce, "lbf"),
        U(UnitCategory.Force, "kip", 1000 * PoundForce, "kips", "kipf"),
        U(UnitCategory.Force, "kilogramforce", G0, "kgf", "kp"),
        U(UnitCategory.Force, "ounceforce", PoundForce / 16, "ozf"),

        // Torque (base: N·m)
        // Hyphenated forms are torque, as on torque wrenches (ft-lb, in-lbs); footpound and ftlb are energy.
        U(UnitCategory.Torque, "newtonmillimeter", 1e-3, "Nmm", "N*mm", "N-mm"),
        U(UnitCategory.Torque, "newtonmeter", 1, "Nm", "N*m", "N·m", "N-m"),
        U(UnitCategory.Torque, "kilonewtonmeter", 1e3, "kNm", "kN*m", "kN-m"),
        U(UnitCategory.Torque, "poundfoot", PoundForce * Foot, "lbf*ft", "lb*ft", "lbft", "ftlbf", "ft*lbf", "lb-ft", "lbf-ft", "ft-lbf", "ft-lb", "ft-lbs", "lbs-ft", "foot-pound", "foot-pounds"),
        U(UnitCategory.Torque, "poundinch", PoundForce * Inch, "lbf*in", "lbin", "inlbf", "in*lbf", "in-lb", "in-lbs", "lb-in", "in-lbf", "lbf-in"),
        U(UnitCategory.Torque, "kipfoot", 1000 * PoundForce * Foot, "kip-ft", "kipft", "ft-kip"),
        U(UnitCategory.Torque, "kipinch", 1000 * PoundForce * Inch, "kip-in", "kipin", "in-kip"),
        U(UnitCategory.Torque, "ounceinch", PoundForce / 16 * Inch, "in-oz", "oz-in", "ozf-in", "in-ozf"),
        U(UnitCategory.Torque, "newtoncentimeter", 1e-2, "Ncm", "N-cm", "N*cm"),
        U(UnitCategory.Torque, "kilogramforcecentimeter", G0 / 100, "kgf-cm", "kgfcm", "kgf*cm"),
        U(UnitCategory.Torque, "meganewtonmeter", 1e6, "MNm", "MN-m", "MN*m"),
        U(UnitCategory.Torque, "kilogramforcemeter", G0, "kgf-m", "kgfm", "kgf*m"),

        // Pressure (base: pascal)
        U(UnitCategory.Pressure, "millipascal", 1e-3, "mPa"),
        U(UnitCategory.Pressure, "pascal", 1, "Pa"),
        U(UnitCategory.Pressure, "hectopascal", 100, "hPa"),
        U(UnitCategory.Pressure, "kilopascal", 1000, "kPa", "kN/m2"),
        U(UnitCategory.Pressure, "megapascal", 1e6, "MPa", "N/mm2"),
        U(UnitCategory.Pressure, "kgf/cm2", G0 * 1e4, "kgf/cm²", "at"), // technical atmosphere
        U(UnitCategory.Pressure, "gigapascal", 1e9, "GPa"),
        U(UnitCategory.Pressure, "bar", 100_000, "bars"),
        U(UnitCategory.Pressure, "millibar", 100, "mbar"),
        U(UnitCategory.Pressure, "atmosphere", 101_325, "atm"),
        U(UnitCategory.Pressure, "psi", PoundForce / (Inch * Inch), "lbf/in2", "psia"), // psia: absolute psi (gauge pressures need an offset)
        U(UnitCategory.Pressure, "ksi", 1000 * PoundForce / (Inch * Inch)),
        U(UnitCategory.Pressure, "psf", PoundForce / (Foot * Foot), "lbf/ft2"),
        U(UnitCategory.Pressure, "mmhg", MmHg),
        U(UnitCategory.Pressure, "torr", 101_325.0 / 760),
        U(UnitCategory.Pressure, "inhg", MmHg * 25.4, "inHg"), // conventional: 13595.1 kg/m³ × g0 × 1 in
        U(UnitCategory.Pressure, "inh2o", Inch * 1000 * G0, "inH2O", "inwc", "inWC", "iwc", "inwg", "inWG"), // conventional water at 4 °C
        U(UnitCategory.Pressure, "fth2o", Foot * 1000 * G0, "ftH2O", "ftwc"),
        U(UnitCategory.Pressure, "mh2o", 1000 * G0, "mH2O", "mwc"),
        U(UnitCategory.Pressure, "cmh2o", 10 * G0, "cmH2O", "cmwc"),
        U(UnitCategory.Pressure, "mmh2o", G0, "mmH2O", "mmwc"),

        // Energy (base: joule)
        U(UnitCategory.Energy, "millijoule", 1e-3, "mJ", "millijoules"),
        U(UnitCategory.Energy, "joule", 1, "J", "joules"),
        U(UnitCategory.Energy, "kilojoule", 1000, "kJ"),
        U(UnitCategory.Energy, "megajoule", 1e6, "MJ"),
        U(UnitCategory.Energy, "gigajoule", 1e9, "GJ"),
        U(UnitCategory.Energy, "calorie", 4.184, "cal", "calories"),
        U(UnitCategory.Energy, "kilocalorie", 4184, "kcal", "Cal"), // the food Calorie is a kilocalorie
        U(UnitCategory.Energy, "watthour", 3600, "Wh"),
        U(UnitCategory.Energy, "kilowatthour", 3.6e6, "kWh"),
        U(UnitCategory.Energy, "megawatthour", 3.6e9, "MWh"),
        U(UnitCategory.Energy, "gigawatthour", 3.6e12, "GWh"),
        U(UnitCategory.Energy, "btu", Btu, "BTU"),
        U(UnitCategory.Energy, "mmbtu", Btu * 1e6, "MMBtu", "MMBTU"),
        U(UnitCategory.Energy, "therm", 1e5 * Btu, "therms"),
        U(UnitCategory.Energy, "footpound", PoundForce * Foot, "ftlb", "ft*lb"),
        U(UnitCategory.Energy, "electronvolt", 1.602176634e-19, "eV"),

        // Power (base: watt)
        U(UnitCategory.Power, "milliwatt", 1e-3, "mW", "milliwatts"),
        U(UnitCategory.Power, "watt", 1, "W", "watts"),
        U(UnitCategory.Power, "kilowatt", 1000, "kW", "kilowatts"),
        U(UnitCategory.Power, "megawatt", 1e6, "MW", "megawatts"),
        U(UnitCategory.Power, "gigawatt", 1e9, "GW", "gigawatts"),
        U(UnitCategory.Power, "horsepower", 550 * PoundForce * Foot, "hp"),
        U(UnitCategory.Power, "metrichorsepower", 75 * G0, "PS", "cv"),
        U(UnitCategory.Power, "btu/h", Btu / 3600, "BTU/h", "btuh", "BTUH", "Btu/hr", "btu/hr"),
        U(UnitCategory.Power, "mbh", Btu * 1000 / 3600, "MBH", "kBtu/h", "kbtuh"), // thousand Btu per hour (HVAC)
        U(UnitCategory.Power, "tonrefrigeration", 12_000 * Btu / 3600, "TR", "tonref", "RT"),
        U(UnitCategory.Power, "kcal/h", 4184.0 / 3600),

        // Density (base: kg/m³)
        U(UnitCategory.Density, "kg/m3", 1, "kg/m³"),
        U(UnitCategory.Density, "g/cm3", 1000, "g/cm³", "g/mL", "g/ml"),
        U(UnitCategory.Density, "g/l", 1, "g/L"),
        U(UnitCategory.Density, "mg/ml", 1, "mg/mL"),
        U(UnitCategory.Density, "ug/ml", 0.001, "µg/mL", "ug/mL", "mcg/mL"),
        U(UnitCategory.Density, "ng/ml", 1e-6, "ng/mL"),
        U(UnitCategory.Density, "lb/ft3", Pound / (Foot * Foot * Foot), "pcf"),
        U(UnitCategory.Density, "lb/gal", Pound / (Gallon / 1000), "ppg"),

        // Frequency and rotation (base: hertz)
        U(UnitCategory.Frequency, "hertz", 1, "Hz"),
        U(UnitCategory.Frequency, "kilohertz", 1e3, "kHz"),
        U(UnitCategory.Frequency, "megahertz", 1e6, "MHz"),
        U(UnitCategory.Frequency, "gigahertz", 1e9, "GHz"),
        U(UnitCategory.Frequency, "rpm", 1.0 / 60, "rev/min"),

        // Data (base: byte). SI prefixes are powers of 1000, IEC prefixes (KiB…) powers of 1024.
        U(UnitCategory.Data, "bit", 1.0 / 8, "bits"),
        U(UnitCategory.Data, "byte", 1, "B", "bytes"),
        U(UnitCategory.Data, "kilobyte", 1e3, "kB", "KB"),
        U(UnitCategory.Data, "megabyte", 1e6, "MB"),
        U(UnitCategory.Data, "gigabyte", 1e9, "GB"),
        U(UnitCategory.Data, "terabyte", 1e12, "TB"),
        U(UnitCategory.Data, "petabyte", 1e15, "PB"),
        U(UnitCategory.Data, "exabyte", 1e18, "EB"),
        U(UnitCategory.Data, "kibibyte", 1024, "KiB"),
        U(UnitCategory.Data, "mebibyte", 1024.0 * 1024, "MiB"),
        U(UnitCategory.Data, "gibibyte", 1024.0 * 1024 * 1024, "GiB"),
        U(UnitCategory.Data, "tebibyte", Math.Pow(1024, 4), "TiB"),
        U(UnitCategory.Data, "pebibyte", Math.Pow(1024, 5), "PiB"),
        U(UnitCategory.Data, "exbibyte", Math.Pow(1024, 6), "EiB"),
        U(UnitCategory.Data, "kilobit", 1e3 / 8, "kbit", "Kb"),
        U(UnitCategory.Data, "megabit", 1e6 / 8, "Mbit", "Mb"),
        U(UnitCategory.Data, "gigabit", 1e9 / 8, "Gbit", "Gb"),
        U(UnitCategory.Data, "terabit", 1e12 / 8, "Tbit", "Tb"),

        // Temperature (converted by formula; absolute temperatures)
        U(UnitCategory.Temperature, "celsius", 1, "C", "°C", "degC", "degc"),
        U(UnitCategory.Temperature, "fahrenheit", 1, "F", "°F", "degF", "degf"),
        U(UnitCategory.Temperature, "kelvin", 1, "K"),
        U(UnitCategory.Temperature, "rankine", 1, "R", "°R", "degR"),

        // Temperature differences (base: kelvin difference): a change of 10 °F is 5.56 °C of change.
        U(UnitCategory.TemperatureDifference, "deltaC", 1, "dC", "ΔC", "Δ°C"),
        U(UnitCategory.TemperatureDifference, "deltaK", 1, "dK", "ΔK"),
        U(UnitCategory.TemperatureDifference, "deltaF", 5.0 / 9, "dF", "ΔF", "Δ°F"),
        U(UnitCategory.TemperatureDifference, "deltaR", 5.0 / 9, "dR", "ΔR"),

        // Angle (base: radian)
        U(UnitCategory.Angle, "radian", 1, "rad", "radians"),
        U(UnitCategory.Angle, "degree", Math.PI / 180, "deg", "degrees", "°"),
        U(UnitCategory.Angle, "arcminute", Math.PI / 10800, "arcmin"),
        U(UnitCategory.Angle, "arcsecond", Math.PI / 648000, "arcsec"),
        U(UnitCategory.Angle, "gradian", Math.PI / 200, "grad", "gon"),
        U(UnitCategory.Angle, "turn", Math.Tau, "turns", "rev", "revolution"),
    ];

    private static readonly Dictionary<string, Unit> Exact = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<Unit>> Folded = new(StringComparer.OrdinalIgnoreCase);

    static Units()
    {
        foreach (var unit in All)
        {
            foreach (var key in unit.Aliases.Prepend(unit.Name))
            {
                if (!Exact.TryAdd(key, unit))
                {
                    throw new InvalidOperationException($"Duplicate unit name: {key}");
                }
                if (!Folded.TryGetValue(key, out var list))
                {
                    Folded[key] = list = [];
                }
                if (!list.Contains(unit))
                {
                    list.Add(unit);
                }
            }
        }
    }

    public static IEnumerable<string> Names => Exact.Keys.Order(StringComparer.Ordinal);

    /// <summary>Prefixes whose upper- and lower-case letters are both prefixes, a factor of 10^9 or more apart.</summary>
    private static string? PrefixName(char c) => c switch
    {
        'm' => "milli",
        'M' => "mega",
        'p' => "pico",
        'P' => "peta",
        'z' => "zepto",
        'Z' => "zetta",
        'y' => "yocto",
        'Y' => "yotta",
        _ => null,
    };

    private static double PrefixFactor(char c) => c switch
    {
        'm' => 1e-3,
        'M' => 1e6,
        'p' => 1e-12,
        'P' => 1e15,
        'z' => 1e-21,
        'Z' => 1e21,
        'y' => 1e-24,
        'Y' => 1e24,
        _ => double.NaN,
    };

    private static readonly int[] PrefixPowers = [1, 2, 3];

    /// <summary>Whether key is a prefix letter on another unit with exactly that factor between them.</summary>
    private static bool IsPrefixed(Unit unit, string key)
    {
        var rest = key[1..];
        var baseUnit = Exact.TryGetValue(rest, out var exact) ? exact : Folded.TryGetValue(rest, out var list) && list.Count == 1 ? list[0] : null;
        return baseUnit is not null && baseUnit.Category == unit.Category
            && PrefixPowers.Any(n => Math.Abs(unit.Factor / baseUnit.Factor / Math.Pow(PrefixFactor(key[0]), n) - 1) < 1e-9); // mm, mm², mm³
    }

    /// <summary>
    /// When name differs from a defined unit only by the case of a prefix letter (mhz for MHz, Mbar for mbar), a
    /// message saying so; matching it would be off by a factor of 10^9.
    /// </summary>
    private static string? PrefixClash(string name)
    {
        if (name.Length < 2 || PrefixName(name[0]) is not { } typed || !Folded.TryGetValue(name, out var units))
        {
            return null;
        }
        var rest = name[1..];
        if (!Exact.ContainsKey(rest) && !Folded.ContainsKey(rest))
        {
            return null; // mph, MMHG: the first letter isn't acting as a prefix
        }
        foreach (var unit in units)
        {
            foreach (var key in unit.Aliases.Prepend(unit.Name))
            {
                // Only a real prefixed unit: MHz is 1e6 Hz, but min (minute) isn't milli-inch.
                if (key.Equals(name, StringComparison.OrdinalIgnoreCase) && key[0] != name[0] && PrefixName(key[0]) is { } meant
                    && IsPrefixed(unit, key))
                {
                    return key == unit.Name
                        ? $"Unit prefixes are case-sensitive: the {meant} unit is written {key}, not with {typed}-. See 'calcx units'."
                        : $"Unit prefixes are case-sensitive: {key} is {unit.Name} ({meant}), not {typed}-. Write it exactly as {key}, or see 'calcx units'.";
                }
            }
        }
        return null;
    }

    private static string? Suggest(string name)
    {
        if (PrefixClash(name) is { } clash && Folded[name].Count == 1)
        {
            return clash;
        }
        if (Folded.TryGetValue(name, out var sameLetters))
        {
            var spelled = sameLetters.SelectMany(u => u.Aliases.Prepend(u.Name).Where(a => a.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(a => $"{a} ({u.Name})"));
            return $"Unit symbols are case-sensitive. Did you mean: {string.Join(", ", spelled)}?";
        }
        var lower = name.ToLowerInvariant();
        foreach (var length in new[] { lower.Length, 3, 2 })
        {
            var prefix = lower[..Math.Min(length, lower.Length)];
            var candidates = All.Where(u => u.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select(u => u.Name).ToList();
            if (candidates.Count > 0 && (candidates.Count <= 8 || length == lower.Length))
            {
                return $"Did you mean: {string.Join(", ", candidates.Take(8))}{(candidates.Count > 8 ? ", …" : "")}?";
            }
        }
        return null;
    }

    public static Unit Find(string name)
    {
        if (Exact.TryGetValue(name, out var unit))
        {
            return unit;
        }
        // A middle dot (kN·m, ft·lbf, also ⋅ and the European N.m) is the same as *, and superscripts are plain
        // digits (N/mm², m³/h; R5-ENG-6, R5-ENG-7).
        var starred = System.Text.RegularExpressions.Regex.Replace(name.Replace('·', '*').Replace('\u22C5', '*').Replace('•', '*'), @"(?<=[A-Za-z])\.(?=[A-Za-z])", "*")
            .Replace('²', '2').Replace('³', '3').Replace('\u03BC', 'µ'); // Greek mu, as typed on many keyboards (R6-ENG-8)
        if (starred != name)
        {
            try
            {
                return Find(starred);
            }
            catch (CalcException)
            {
                // fall through to the message for the name as typed
            }
        }
        // Longer names ignore case, as long as that is unambiguous and doesn't change a prefix (mPa ≠ MPa).
        if (name.Length >= 3 && Folded.TryGetValue(name, out var candidates))
        {
            if (candidates.Count == 1 && PrefixClash(name) is null)
            {
                return candidates[0];
            }
            // MPA is MPa, not mPa: the prefix letter's case decides. All lower case (mpa) stays ambiguous.
            var samePrefix = candidates.Where(u => u.Aliases.Prepend(u.Name).Any(k => k.Equals(name, StringComparison.OrdinalIgnoreCase) && k[0] == name[0])).ToList();
            // Only when the first letter is a prefix whose case decides (M vs m): CAL could be cal or Cal (×1000).
            if (samePrefix.Count == 1 && candidates.Count > 1 && name.Any(char.IsUpper) && PrefixName(name[0]) is not null)
            {
                return samePrefix[0];
            }
        }
        // A gauge pressure isn't psi with a different name: it needs the atmosphere added (R6-ENG-8).
        if (name.ToLowerInvariant() is "psig" or "barg" or "kpag")
        {
            throw CalcException.Usage($"'{name}' is a gauge pressure, which calcx doesn't convert",
                $"Add the atmosphere first (absolute = gauge + 14.696 psi or 1.01325 bar), then convert the absolute pressure ({name[..^1]}a).");
        }
        throw CalcException.Usage($"Unknown unit '{name}'", Suggest(name) ?? "Run 'calcx units' to list every unit.");
    }

    private static double ToKelvin(double v, Unit u) => u.Name switch
    {
        "celsius" => v + 273.15,
        "fahrenheit" => (v + 459.67) * 5 / 9,
        "rankine" => v * 5 / 9,
        _ => v,
    };

    /// <summary>
    /// Temperature conversion in decimal arithmetic on the number as written: 283.15 K is exactly 50 °F, where
    /// doubles give 49.9999999999999 (283.15 has no exact binary form). Null outside decimal's range.
    /// </summary>
    private static double? DecimalTemperature(double v, string from, string to)
    {
        // decimal keeps 28 places, so tiny values (1e-27 K) would lose digits: they take the double path.
        if (!double.IsFinite(v) || Math.Abs(v) > 1e20 || (v != 0 && Math.Abs(v) < 1e-6))
        {
            return null;
        }
        var d = decimal.Parse(v.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
        // Rankine and kelvin are both absolute: scale directly, without going through Celsius (1 R K was 1 ulp low).
        if ((from, to) is ("rankine", "kelvin") or ("kelvin", "rankine"))
        {
            return (double)(from == "rankine" ? d * 5 / 9 : d * 9 / 5);
        }
        var celsius = from switch
        {
            "celsius" => d,
            "fahrenheit" => (d - 32) * 5 / 9,
            "kelvin" => d - 273.15m,
            "rankine" => (d - 491.67m) * 5 / 9,
            _ => (decimal?)null,
        };
        var result = celsius is not { } c ? null : to switch
        {
            "celsius" => c,
            "fahrenheit" => c * 9 / 5 + 32,
            "kelvin" => c + 273.15m,
            "rankine" => (c + 273.15m) * 9 / 5,
            _ => (decimal?)null,
        };
        return result is { } r ? (double)r : null;
    }

    /// <summary>
    /// Direct formulas for the common pairs, so 0 °C is exactly 32 °F (going through kelvin adds 273.15 and
    /// leaves rounding noise: 31.9999999999999).
    /// </summary>
    private static double? Temperature(double v, string from, string to) => (from, to) switch
    {
        ("celsius", "fahrenheit") => v * 9 / 5 + 32,
        ("fahrenheit", "celsius") => (v - 32) * 5 / 9,
        ("fahrenheit", "rankine") => v + 459.67,
        ("rankine", "fahrenheit") => v - 459.67,
        ("kelvin", "rankine") => v * 9 / 5,
        ("rankine", "kelvin") => v * 5 / 9,
        _ => null,
    };

    private static double FromKelvin(double k, Unit u) => u.Name switch
    {
        "celsius" => k - 273.15,
        "fahrenheit" => k * 9 / 5 - 459.67,
        "rankine" => k * 9 / 5,
        _ => k,
    };

    public static string CategoryName(UnitCategory c) => c switch
    {
        UnitCategory.TemperatureDifference => "temperature difference",
        _ => c.ToString().ToLowerInvariant(),
    };

    public static double Convert(double value, string fromName, string toName)
    {
        var from = Find(fromName);
        var to = Find(toName);
        if (from.Category != to.Category)
        {
            var hint = (from.Category, to.Category) switch
            {
                (UnitCategory.Temperature, UnitCategory.TemperatureDifference) or (UnitCategory.TemperatureDifference, UnitCategory.Temperature) =>
                    "To convert a temperature change, use difference units on both sides: calcx convert 10 dF dC",
                (UnitCategory.Energy, UnitCategory.Torque) or (UnitCategory.Torque, UnitCategory.Energy) =>
                    "Torque and energy are both force × distance but different quantities: for torque use ft-lb, lb-ft, in-lb, N-m, kN-m; for energy footpound, ftlb, J.",
                _ => null,
            };
            throw CalcException.Usage($"Can't convert {CategoryName(from.Category)} ({from.Name}) to {CategoryName(to.Category)} ({to.Name})", hint);
        }
        if (from.Category == UnitCategory.Temperature)
        {
            var kelvin = ToKelvin(value, from);
            // Decided exactly in decimal where possible (-273.15 C is exactly 0 K): the old tolerance of 1e-9 K let
            // -459.670000001 F through as -1e-9 R (R5-ENG-1).
            if ((DecimalTemperature(value, from.Name, "kelvin") ?? kelvin) < 0)
            {
                throw CalcException.Usage(
                    $"{Format.Shortest(value)} {from.Name} is below absolute zero",
                    "For a temperature change, use difference units: dC, dF, dK, dR.");
            }
            return from == to ? value : DecimalTemperature(value, from.Name, to.Name) ?? Temperature(value, from.Name, to.Name) ?? FromKelvin(kelvin, to);
        }
        if (from.Category == UnitCategory.TemperatureDifference && from != to && double.IsFinite(value) && Math.Abs(value) is >= 1e-6 and <= 1e20)
        {
            // Exact as written, like absolute temperatures: 0.3 dC is 0.54 dF, not 0.5399999999999999.
            var d = decimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
            var kelvins = from.Name is "deltaF" or "deltaR" ? d * 5 / 9 : d;
            return (double)(to.Name is "deltaF" or "deltaR" ? kelvins * 9 / 5 : kelvins);
        }
        return from == to ? value : value * from.Factor / to.Factor;
    }

    /// <summary>"= 0.3048 m": the definition shown by calcx units.</summary>
    /// <summary>The unit a category's factors are relative to (m, kg, Pa…).</summary>
    public static string BaseUnit(UnitCategory c) => c switch
    {
        UnitCategory.Length => "m",
        UnitCategory.Area => "m²",
        UnitCategory.Volume => "L",
        UnitCategory.Mass => "kg",
        UnitCategory.Time => "s",
        UnitCategory.Speed => "m/s",
        UnitCategory.Flow => "m³/s",
        UnitCategory.Force => "N",
        UnitCategory.Torque => "N·m",
        UnitCategory.Pressure => "Pa",
        UnitCategory.Energy => "J",
        UnitCategory.Power => "W",
        UnitCategory.Density => "kg/m³",
        UnitCategory.Frequency => "Hz",
        UnitCategory.Data => "B",
        UnitCategory.TemperatureDifference => "K of difference",
        UnitCategory.Angle => "rad",
        UnitCategory.Temperature => "K",
        _ => "",
    };

    public static string Definition(Unit u)
    {
        var baseUnit = BaseUnit(u.Category);
        if (u.Category == UnitCategory.Temperature)
        {
            return u.Name switch
            {
                "celsius" => "K − 273.15",
                "fahrenheit" => "K × 9/5 − 459.67",
                "rankine" => "K × 9/5",
                _ => "absolute",
            };
        }
        return $"= {Format.Shortest(u.Factor)} {baseUnit}"; // 1e-6, not .NET's 1E-06
    }
}
