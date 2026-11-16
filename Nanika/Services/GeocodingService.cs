using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nanika.Services
{
    internal sealed record GeocodedPlace(string Name, double Latitude, double Longitude)
    {
        public string LatitudeText => Latitude.ToString(CultureInfo.InvariantCulture);
        public string LongitudeText => Longitude.ToString(CultureInfo.InvariantCulture);
    }

    internal sealed class GeocodingService
    {
        // HttpClient의 수명은 호출자가 관리합니다. 기존 공유 클라이언트를 재사용합니다.
        private readonly HttpClient client;

        public GeocodingService(HttpClient client) => this.client = client;

        public async Task<GeocodedPlace?> FindAsync(string city, CancellationToken cancellationToken = default)
        {
            city = city.Trim();
            GeocodedPlace? result = await FindQueryAsync(city, city, false, cancellationToken).ConfigureAwait(false);
            if (result != null) return result;
            string? alias = city switch
            {
                "서울" or "서울시" or "서울특별시" => "Seoul",
                "부산" or "부산시" or "부산광역시" => "Busan",
                "인천" or "인천시" or "인천광역시" => "Incheon",
                "대구" or "대구시" or "대구광역시" => "Daegu",
                "대전" or "대전시" or "대전광역시" => "Daejeon",
                "광주" or "광주광역시" => "Gwangju",
                "울산" or "울산시" or "울산광역시" => "Ulsan",
                "세종" or "세종시" or "세종특별자치시" => "Sejong",
                "제주" or "제주시" or "제주도" => "Jeju",
                _ => null
            };
            return alias == null ? null : await FindQueryAsync(alias, city, true, cancellationToken).ConfigureAwait(false);
        }

        private async Task<GeocodedPlace?> FindQueryAsync(string query, string city, bool requireKorea,
            CancellationToken cancellationToken)
        {
            string url = "https://geocoding-api.open-meteo.com/v1/search?name=" +
                Uri.EscapeDataString(query) + (requireKorea ? "&count=10" : "&count=1") + "&language=ko&format=json";
            string json = await client.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (!root.TryGetProperty("results", out JsonElement results) || results.GetArrayLength() == 0)
                return null;

            foreach (JsonElement place in results.EnumerateArray())
            {
                if (requireKorea && (!place.TryGetProperty("country_code", out var country) || country.GetString() != "KR"))
                    continue;
                return new GeocodedPlace(place.GetProperty("name").GetString() ?? city,
                    place.GetProperty("latitude").GetDouble(), place.GetProperty("longitude").GetDouble());
            }
            return null;
        }
    }
}
