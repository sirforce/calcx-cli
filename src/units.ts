import { usageError } from './core/errors.js';

export type UnitCategory =
  'length' | 'area' | 'volume' | 'mass' | 'time' | 'speed' | 'data' | 'temperature' | 'energy' | 'pressure' | 'angle';

export interface Unit {
  readonly name: string;
  readonly category: UnitCategory;
  /** Multiply by this to get the category's base unit (not used for temperature). */
  readonly factor: number;
  readonly aliases: readonly string[];
}

// Exact definitions where they exist (international yard and pound, US customary volume, IEC/SI data units).
const U = (category: UnitCategory, name: string, factor: number, ...aliases: string[]): Unit => ({ name, category, factor, aliases });

const INCH = 0.0254;
const GALLON = 3.785411784; // US liquid gallon, exactly 231 in³
const DAY = 86_400;
const YEAR = 365.2425 * DAY; // Gregorian average year

export const UNITS: readonly Unit[] = [
  // length (base: metre)
  U('length', 'meter', 1, 'm', 'meters', 'metre', 'metres'),
  U('length', 'kilometer', 1000, 'km', 'kilometers', 'kilometre', 'kilometres'),
  U('length', 'centimeter', 0.01, 'cm', 'centimeters', 'centimetre', 'centimetres'),
  U('length', 'millimeter', 0.001, 'mm', 'millimeters', 'millimetre', 'millimetres'),
  U('length', 'micrometer', 1e-6, 'um', 'µm', 'micron', 'microns'),
  U('length', 'nanometer', 1e-9, 'nm', 'nanometers'),
  U('length', 'inch', INCH, 'in', 'inches'),
  U('length', 'foot', 12 * INCH, 'ft', 'feet'),
  U('length', 'yard', 36 * INCH, 'yd', 'yards'),
  U('length', 'mile', 63360 * INCH, 'mi', 'miles'),
  U('length', 'nauticalmile', 1852, 'nmi', 'nauticalmiles'),
  U('length', 'lightyear', 9_460_730_472_580_800, 'ly', 'lightyears'),
  U('length', 'au', 149_597_870_700, 'astronomicalunit'),

  // area (base: m²)
  U('area', 'sqmeter', 1, 'm2', 'm²', 'sqm'),
  U('area', 'sqkilometer', 1e6, 'km2', 'km²', 'sqkm'),
  U('area', 'sqcentimeter', 1e-4, 'cm2', 'cm²'),
  U('area', 'sqfoot', (12 * INCH) ** 2, 'ft2', 'ft²', 'sqft'),
  U('area', 'sqinch', INCH ** 2, 'in2', 'in²', 'sqin'),
  U('area', 'sqyard', (36 * INCH) ** 2, 'yd2', 'yd²', 'sqyd'),
  U('area', 'sqmile', (63360 * INCH) ** 2, 'mi2', 'mi²', 'sqmi'),
  U('area', 'acre', 4046.8564224, 'acres', 'ac'),
  U('area', 'hectare', 10_000, 'ha', 'hectares'),

  // volume (base: litre)
  U('volume', 'liter', 1, 'l', 'L', 'liters', 'litre', 'litres'),
  U('volume', 'milliliter', 0.001, 'ml', 'mL', 'milliliters', 'millilitre', 'millilitres'),
  U('volume', 'cubicmeter', 1000, 'm3', 'm³'),
  U('volume', 'gallon', GALLON, 'gal', 'gallons'),
  U('volume', 'quart', GALLON / 4, 'qt', 'quarts'),
  U('volume', 'pint', GALLON / 8, 'pt', 'pints'),
  U('volume', 'cup', GALLON / 16, 'cups'),
  U('volume', 'fluidounce', GALLON / 128, 'floz', 'fl_oz', 'fluid_ounce', 'fluidounces'),
  U('volume', 'tablespoon', GALLON / 256, 'tbsp', 'tablespoons'),
  U('volume', 'teaspoon', GALLON / 768, 'tsp', 'teaspoons'),
  U('volume', 'cubicinch', INCH ** 3 * 1000, 'in3', 'in³'),
  U('volume', 'cubicfoot', (12 * INCH) ** 3 * 1000, 'ft3', 'ft³'),
  U('volume', 'imperialgallon', 4.54609, 'impgal', 'ukgal'),

  // mass (base: kilogram)
  U('mass', 'kilogram', 1, 'kg', 'kilograms'),
  U('mass', 'gram', 0.001, 'g', 'grams'),
  U('mass', 'milligram', 1e-6, 'mg', 'milligrams'),
  U('mass', 'microgram', 1e-9, 'ug', 'µg', 'mcg', 'micrograms'),
  U('mass', 'tonne', 1000, 't', 'tonnes', 'metricton'),
  U('mass', 'pound', 0.45359237, 'lb', 'lbs', 'pounds'),
  U('mass', 'ounce', 0.45359237 / 16, 'oz', 'ounces'),
  U('mass', 'stone', 0.45359237 * 14, 'st', 'stones'),
  U('mass', 'ton', 0.45359237 * 2000, 'tons', 'shortton', 'uston'),
  U('mass', 'longton', 0.45359237 * 2240, 'ukton'),

  // time (base: second)
  U('time', 'nanosecond', 1e-9, 'ns', 'nanoseconds'),
  U('time', 'microsecond', 1e-6, 'us', 'µs', 'microseconds'),
  U('time', 'millisecond', 0.001, 'ms', 'milliseconds'),
  U('time', 'second', 1, 's', 'sec', 'secs', 'seconds'),
  U('time', 'minute', 60, 'min', 'mins', 'minutes'),
  U('time', 'hour', 3600, 'h', 'hr', 'hrs', 'hours'),
  U('time', 'day', DAY, 'd', 'days'),
  U('time', 'week', 7 * DAY, 'wk', 'weeks'),
  U('time', 'month', YEAR / 12, 'mo', 'months'),
  U('time', 'year', YEAR, 'yr', 'y', 'years'),

  // speed (base: m/s)
  U('speed', 'mps', 1, 'm/s'),
  U('speed', 'kph', 1000 / 3600, 'km/h', 'kmh', 'kmph'),
  U('speed', 'mph', (63360 * INCH) / 3600, 'mi/h'),
  U('speed', 'knot', 1852 / 3600, 'kn', 'kt', 'knots'),
  U('speed', 'fps', 12 * INCH, 'ft/s'),

  // data (base: byte). SI prefixes are powers of 1000, IEC prefixes (KiB…) powers of 1024.
  U('data', 'bit', 1 / 8, 'bits'),
  U('data', 'byte', 1, 'B', 'bytes'),
  U('data', 'kilobyte', 1e3, 'kB', 'KB'),
  U('data', 'megabyte', 1e6, 'MB'),
  U('data', 'gigabyte', 1e9, 'GB'),
  U('data', 'terabyte', 1e12, 'TB'),
  U('data', 'petabyte', 1e15, 'PB'),
  U('data', 'kibibyte', 1024, 'KiB'),
  U('data', 'mebibyte', 1024 ** 2, 'MiB'),
  U('data', 'gibibyte', 1024 ** 3, 'GiB'),
  U('data', 'tebibyte', 1024 ** 4, 'TiB'),
  U('data', 'pebibyte', 1024 ** 5, 'PiB'),
  U('data', 'kilobit', 1e3 / 8, 'kbit', 'kb'),
  U('data', 'megabit', 1e6 / 8, 'Mbit', 'Mb'),
  U('data', 'gigabit', 1e9 / 8, 'Gbit', 'Gb'),

  // temperature (converted by formula)
  U('temperature', 'celsius', 1, 'c', 'C', '°C', 'degc'),
  U('temperature', 'fahrenheit', 1, 'f', 'F', '°F', 'degf'),
  U('temperature', 'kelvin', 1, 'k', 'K'),

  // energy (base: joule)
  U('energy', 'joule', 1, 'J', 'joules'),
  U('energy', 'kilojoule', 1000, 'kJ'),
  U('energy', 'calorie', 4.184, 'cal', 'calories'),
  U('energy', 'kilocalorie', 4184, 'kcal', 'Cal'),
  U('energy', 'watthour', 3600, 'Wh'),
  U('energy', 'kilowatthour', 3.6e6, 'kWh'),
  U('energy', 'btu', 1055.05585262, 'BTU'),
  U('energy', 'electronvolt', 1.602176634e-19, 'eV'),

  // pressure (base: pascal)
  U('pressure', 'pascal', 1, 'Pa'),
  U('pressure', 'kilopascal', 1000, 'kPa'),
  U('pressure', 'bar', 100_000, 'bars'),
  U('pressure', 'atmosphere', 101_325, 'atm'),
  U('pressure', 'psi', 6894.757293168361, 'lbf/in2'),
  U('pressure', 'mmhg', 133.322387415, 'torr'),

  // angle (base: radian)
  U('angle', 'radian', 1, 'rad', 'radians'),
  U('angle', 'degree', Math.PI / 180, 'deg', 'degrees', '°'),
  U('angle', 'gradian', Math.PI / 200, 'grad', 'gon'),
  U('angle', 'turn', 2 * Math.PI, 'turns', 'rev', 'revolution'),
];

// Case-sensitive aliases win (MB is megabyte, Mb is megabit); otherwise matching ignores case.
const exact = new Map<string, Unit>();
const folded = new Map<string, Unit>();
for (const unit of UNITS) {
  for (const key of [unit.name, ...unit.aliases]) {
    exact.set(key, unit);
    if (!folded.has(key.toLowerCase())) folded.set(key.toLowerCase(), unit);
  }
}

function suggest(name: string): string | undefined {
  const lower = name.toLowerCase();
  for (const length of [lower.length, 3, 2]) {
    const candidates = UNITS.filter((u) => u.name.startsWith(lower.slice(0, length))).map((u) => u.name);
    if (candidates.length > 0 && candidates.length <= 8) return `Did you mean: ${candidates.join(', ')}?`;
  }
  return undefined;
}

export function findUnit(name: string): Unit {
  const unit = exact.get(name) ?? folded.get(name.toLowerCase());
  if (!unit) throw usageError(`Unknown unit '${name}'`, suggest(name) ?? "Run 'calc units' to list every unit.");
  return unit;
}

function toCelsius(v: number, u: Unit): number {
  if (u.name === 'fahrenheit') return ((v - 32) * 5) / 9;
  if (u.name === 'kelvin') return v - 273.15;
  return v;
}

function fromCelsius(c: number, u: Unit): number {
  if (u.name === 'fahrenheit') return (c * 9) / 5 + 32;
  if (u.name === 'kelvin') return c + 273.15;
  return c;
}

export function convertUnits(value: number, fromName: string, toName: string): number {
  const from = findUnit(fromName);
  const to = findUnit(toName);
  if (from.category !== to.category) {
    throw usageError(`Can't convert ${from.category} (${from.name}) to ${to.category} (${to.name})`);
  }
  if (from.category === 'temperature') {
    const k = toCelsius(value, from) + 273.15;
    if (k < -1e-9) throw usageError(`${value} ${from.name} is below absolute zero`);
    return fromCelsius(toCelsius(value, from), to);
  }
  if (from === to) return value;
  return (value * from.factor) / to.factor;
}
