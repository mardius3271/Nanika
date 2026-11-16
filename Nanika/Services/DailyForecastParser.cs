using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Nanika.Services
{
    internal sealed record DailyForecast(DateTime Date, double MinimumTemperature,
        double MaximumTemperature, int WeatherCode, double? PrecipitationProbability);

    internal static class DailyForecastParser
    {
        public static IReadOnlyList<DailyForecast> Parse(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("daily", out var daily) || daily.ValueKind != JsonValueKind.Object)
                throw new JsonException("Missing daily forecast.");
            JsonElement dates = RequiredArray(daily, "time");
            int count = dates.GetArrayLength();
            if (count == 0) return Array.Empty<DailyForecast>();
            JsonElement min = RequiredArray(daily, "temperature_2m_min");
            JsonElement max = RequiredArray(daily, "temperature_2m_max");
            JsonElement codes = RequiredArray(daily, "weather_code");
            if (min.GetArrayLength() != count || max.GetArrayLength() != count || codes.GetArrayLength() != count)
                throw new JsonException("Forecast array lengths differ.");
            daily.TryGetProperty("precipitation_probability_max", out var probabilities);
            var forecasts = new List<DailyForecast>(count);
            for (int i = 0; i < count; i++)
            {
                if (dates[i].ValueKind != JsonValueKind.String ||
                    !DateTime.TryParseExact(dates[i].GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime date) ||
                    codes[i].ValueKind != JsonValueKind.Number || !codes[i].TryGetInt32(out int code))
                    throw new JsonException("Invalid forecast date or weather code.");
                double? probability = null;
                if (probabilities.ValueKind == JsonValueKind.Array && i < probabilities.GetArrayLength())
                {
                    JsonElement value = probabilities[i];
                    if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number) &&
                        double.IsFinite(number) && number >= 0 && number <= 100)
                        probability = number;
                }
                forecasts.Add(new DailyForecast(date, RequiredNumber(min[i]), RequiredNumber(max[i]), code, probability));
            }
            return forecasts;
        }

        private static JsonElement RequiredArray(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array)
                throw new JsonException("Missing forecast array: " + name);
            return array;
        }

        private static double RequiredNumber(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double number) || !double.IsFinite(number))
                throw new JsonException("Invalid forecast temperature.");
            return number;
        }
    }
}
