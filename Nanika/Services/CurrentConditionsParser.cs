using System.Text.Json;

namespace Nanika.Services
{
    internal sealed record CurrentWeather(double Temperature, double ApparentTemperature, int WeatherCode);
    internal sealed record CurrentAirQuality(double Pm10, double Pm25);

    internal static class CurrentConditionsParser
    {
        public static CurrentWeather ParseWeather(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement current = RequiredCurrent(document.RootElement);
            double temperature = RequiredNumber(current, "temperature_2m");
            double apparent = RequiredNumber(current, "apparent_temperature");
            if (!current.TryGetProperty("weather_code", out var code) ||
                code.ValueKind != JsonValueKind.Number || !code.TryGetInt32(out int value))
                throw new JsonException("Invalid weather code.");
            // 알 수 없는 정수 코드는 기존 설명 함수에서 처리합니다.
            return new CurrentWeather(temperature, apparent, value);
        }

        public static CurrentAirQuality ParseAirQuality(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement current = RequiredCurrent(document.RootElement);
            double pm10 = RequiredNumber(current, "pm10");
            double pm25 = RequiredNumber(current, "pm2_5");
            if (pm10 < 0 || pm25 < 0) throw new JsonException("Negative particulate concentration.");
            return new CurrentAirQuality(pm10, pm25);
        }

        private static JsonElement RequiredCurrent(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("current", out var current) ||
                current.ValueKind != JsonValueKind.Object)
                throw new JsonException("Missing current conditions.");
            return current;
        }

        private static double RequiredNumber(JsonElement current, string name)
        {
            if (!current.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number ||
                !value.TryGetDouble(out double number) || !double.IsFinite(number))
                throw new JsonException("Invalid current value: " + name);
            return number;
        }
    }
}
