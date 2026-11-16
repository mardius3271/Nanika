using Nanika.Character;
using Nanika.Events;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using Nanika.Conversation;
using Nanika.Services;
using System.Net.Http;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Media.Control;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Nanika
{
    public partial class MainWindow
    {
        private readonly PendingRequestGate informationRequests = new();
        private readonly GeocodingService geocodingService = new(weatherHttpClient);

        private async Task RunInformationRequestAsync(string key, Func<Task> operation)
        {
            try
            {
                if (!await informationRequests.TryRunAsync(key, async () =>
                {
                    UpdateInformationRequestDisplay();
                    await operation();
                }))
                    ShowDialogue(DialogueCatalog.Text("information.alreadyLoading"));
            }
            finally
            {
                UpdateInformationRequestDisplay();
            }
        }

        private void UpdateInformationRequestDisplay()
        {
            int count = informationRequests.Count;
            InformationRequestText.Text = count > 0 ? $"정보 조회 중 · {count}건" : "";
            InformationRequestText.ToolTip = count > 0
                ? "날씨·미세먼지·뉴스·브리핑·위키 정보·환율을 조회하고 있습니다. 다른 명령을 입력해도 됩니다." : null;
            InformationRequestText.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            AiUsageText.Visibility = count > 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private async Task ShowCurrentWeatherAsync(string city)
        {
            await RunInformationRequestAsync("current-weather" + ":" + city.Trim(), () => ShowCurrentWeatherAsyncCore(city));
        }

        private async Task ShowCurrentWeatherAsyncCore(string city)
        {
            try
            {
                GeocodedPlace? place = await geocodingService.FindAsync(city);
                if (place == null)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ShowCurrentWeatherAsync.001", city));
                    return;
                }

                string placeName = place.Name;
                string latitudeText = place.LatitudeText;
                string longitudeText = place.LongitudeText;
                string weatherUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&current=temperature_2m,apparent_temperature,weather_code" + "&timezone=auto";
                string weatherJson = await weatherHttpClient.GetStringAsync(weatherUrl);
                CurrentWeather weather = CurrentConditionsParser.ParseWeather(weatherJson);
                double temperature = weather.Temperature;
                double apparentTemperature = weather.ApparentTemperature;
                int weatherCode = weather.WeatherCode;

                string description = DescribeWeatherCode(weatherCode);
                // 날씨 정보를 가져온 뒤, 같은 지역의 대기질도 확인합니다.
                string airQualitySummary = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.002");
                try
                {
                    string airQualityUrl = "https://air-quality-api.open-meteo.com/v1/air-quality" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&current=pm10,pm2_5&timezone=auto";
                    string airQualityJson = await weatherHttpClient.GetStringAsync(airQualityUrl);
                    CurrentAirQuality air = CurrentConditionsParser.ParseAirQuality(airQualityJson);
                    double pm10 = air.Pm10;
                    double pm25 = air.Pm25;

                    string pm10Grade = pm10 <= 30 ? "좋음" : pm10 <= 80 ? "보통" : pm10 <= 150 ? "나쁨" : "매우 나쁨";
                    string pm25Grade = pm25 <= 15 ? "좋음" : pm25 <= 35 ? "보통" : pm25 <= 75 ? "나쁨" : "매우 나쁨";
                    airQualitySummary = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.003", pm10, pm10Grade) + DialogueCatalog.Text("main.ShowCurrentWeatherAsync.004", pm25, pm25Grade);
                }
                catch (Exception)
                {
                    // 대기질 조회에 실패해도 날씨 정보는 아래에서 표시합니다.
                }

                string dialogue = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.005", placeName, description) + DialogueCatalog.Text("main.ShowCurrentWeatherAsync.006", temperature, apparentTemperature) + airQualitySummary;
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherCheck", Dialogue = DialogueCatalog.Text("main.ShowCurrentWeatherAsync.007", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowCurrentWeatherAsync.008"));
            }
        }

        private async Task ShowTomorrowWeatherAsync(string city)
        {
            await RunInformationRequestAsync("tomorrow-weather" + ":" + city.Trim(), () => ShowTomorrowWeatherAsyncCore(city));
        }

        private async Task ShowTomorrowWeatherAsyncCore(string city)
        {
            try
            {
                GeocodedPlace? place = await geocodingService.FindAsync(city);
                if (place == null)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.001", city));
                    return;
                }

                string placeName = place.Name;
                string latitudeText = place.LatitudeText;
                string longitudeText = place.LongitudeText;
                string weatherUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" + "&forecast_days=2&timezone=auto";
                string weatherJson = await weatherHttpClient.GetStringAsync(weatherUrl);
                var forecasts = DailyForecastParser.Parse(weatherJson);
                if (forecasts.Count < 2)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.002"));
                    return;
                }
                DailyForecast forecast = forecasts[1];
                DateTime forecastDate = forecast.Date;
                double minimumTemperature = forecast.MinimumTemperature;
                double maximumTemperature = forecast.MaximumTemperature;
                int weatherCode = forecast.WeatherCode;
                double? precipitationProbability = forecast.PrecipitationProbability;

                string description = DescribeWeatherCode(weatherCode);
                string precipitationText = precipitationProbability.HasValue ? DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.003", precipitationProbability.Value) : DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.004");
                string dialogue = DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.005", placeName, forecastDate.Month, forecastDate.Day, description) + DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.006", minimumTemperature, maximumTemperature) + precipitationText;
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherForecastCheck", Dialogue = DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.007", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeatherForecastReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowTomorrowWeatherAsync.008"));
            }
        }

        private async Task ShowLatestNewsAsync()
        {
            await RunInformationRequestAsync("news", () => ShowLatestNewsAsyncCore());
        }

        private async Task ShowLatestNewsAsyncCore()
        {
            try
            {
                const string newsUrl = "https://news.sbs.co.kr/news/headlineRssFeed.do?plink=RSSREADER";
                string newsXml = await weatherHttpClient.GetStringAsync(newsUrl);
                XDocument newsDocument = XDocument.Parse(newsXml);
                List<string> titles = newsDocument.Descendants("item").Select(item => item.Element("title")?.Value.Trim() ?? "").Where(title => title.Length > 0).Take(3).ToList();
                if (titles.Count == 0)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ShowLatestNewsAsync.001"));
                    return;
                }

                string dialogue = DialogueCatalog.Text("main.ShowLatestNewsAsync.002") + string.Join("\n", titles.Select((title, index) => $"{index + 1}. {title}"));
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "NewsCheck", Dialogue = "뉴스", Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "NewsReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowLatestNewsAsync.003"));
            }
        }

        private async Task ShowDailyBriefingAsync()
        {
            await RunInformationRequestAsync("briefing", () => ShowDailyBriefingAsyncCore());
        }

        private async Task ShowDailyBriefingAsyncCore()
        {
            DateTime today = DateTime.Today;
            string city = memory.WeatherCity?.Trim() ?? "";
            string weatherSummary;
            if (string.IsNullOrWhiteSpace(city))
            {
                weatherSummary = DialogueCatalog.Text("main.ShowDailyBriefingAsync.001");
            }
            else
            {
                try
                {
                    weatherSummary = await GetTodayWeatherSummaryAsync(city);
                }
                catch (Exception)
                {
                    weatherSummary = DialogueCatalog.Text("main.ShowDailyBriefingAsync.002");
                }
            }

            List<PlannerItem> todayReminders = memory.PlannerItems.Where(item => item.Type == PlannerItemType.Reminder && !item.IsCompleted && item.Date.HasValue && item.Date.Value.Date == today).OrderBy(item => item.Date).ToList();
            string scheduleSummary = todayReminders.Count == 0 ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.003") : DialogueCatalog.Text("main.ShowDailyBriefingAsync.004") + string.Join("\n", todayReminders.Select(item => $"• {item.Date?.ToString("HH:mm") ?? "시간 미정"}  {item.Title}"));
            List<PlannerItem> pendingTodos = memory.PlannerItems.Where(item => item.Type == PlannerItemType.Todo && !item.IsCompleted).ToList();
            string todoSummary = pendingTodos.Count == 0 ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.005") : DialogueCatalog.Text("main.ShowDailyBriefingAsync.006") + string.Join("\n", pendingTodos.Select((item, index) => $"{index + 1}. {item.Title}" + (item.Date.HasValue ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.007", item.Date.Value) : "")));
            List<PlannerItem> todaysImportantDates = memory.PlannerItems.Where(item => item.Type == PlannerItemType.ImportantDate && item.Date.HasValue && (item.RepeatsAnnually ? item.Date.Value.Month == today.Month && item.Date.Value.Day == today.Day : item.Date.Value.Date == today)).ToList();
            string importantDateSummary = todaysImportantDates.Count == 0 ? DialogueCatalog.Text("main.ShowDailyBriefingAsync.008") : DialogueCatalog.Text("main.ShowDailyBriefingAsync.009") + string.Join("\n", todaysImportantDates.Select(item => $"• {item.Title}"));
            string dialogue = DialogueCatalog.Text("main.ShowDailyBriefingAsync.010", today.Month, today.Day) + $"{weatherSummary}\n\n{scheduleSummary}\n\n" + $"{todoSummary}\n\n{importantDateSummary}";
            DateTime now = DateTime.Now;
            memory.History.Add(new DialogueRecord { Time = now, EventName = "DailyBriefing", Dialogue = "오늘 브리핑", Expression = "normal" });
            memory.History.Add(new DialogueRecord { Time = now, EventName = "DailyBriefingReply", Dialogue = dialogue, Expression = "normal" });
            memory.LastDialogue = dialogue;
            memory.InteractionCount++;
            SaveMemory();
            SetCharacterImage("normal");
            ShowDialogue(dialogue);
        }

        private async Task<string> GetTodayWeatherSummaryAsync(string city)
        {
            GeocodedPlace? place = await geocodingService.FindAsync(city);
            if (place == null)
            {
                return DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.001", city);
            }

            string placeName = place.Name;
            string latitudeText = place.LatitudeText;
            string longitudeText = place.LongitudeText;
            string weatherUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" + "&forecast_days=1&timezone=auto";
            string weatherJson = await weatherHttpClient.GetStringAsync(weatherUrl);
            var forecasts = DailyForecastParser.Parse(weatherJson);
            if (forecasts.Count == 0)
                return DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.002");
            DailyForecast forecast = forecasts[0];
            double minimumTemperature = forecast.MinimumTemperature;
            double maximumTemperature = forecast.MaximumTemperature;
            int weatherCode = forecast.WeatherCode;
            double? precipitationProbability = forecast.PrecipitationProbability;

            string description = DescribeWeatherCode(weatherCode);
            string precipitationText = precipitationProbability.HasValue ? DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.003", precipitationProbability.Value) : DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.004");
            return DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.005", placeName, description) + DialogueCatalog.Text("main.GetTodayWeatherSummaryAsync.006", minimumTemperature, maximumTemperature) + precipitationText;
        }

        private async Task ShowCurrentAirQualityAsync(string city)
        {
            await RunInformationRequestAsync("air-quality" + ":" + city.Trim(), () => ShowCurrentAirQualityAsyncCore(city));
        }

        private async Task ShowCurrentAirQualityAsyncCore(string city)
        {
            try
            {
                GeocodedPlace? place = await geocodingService.FindAsync(city);
                if (place == null)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.001", city));
                    return;
                }

                string placeName = place.Name;
                string latitudeText = place.LatitudeText;
                string longitudeText = place.LongitudeText;
                string airQualityUrl = "https://air-quality-api.open-meteo.com/v1/air-quality" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&current=pm10,pm2_5&timezone=auto";
                string airQualityJson = await weatherHttpClient.GetStringAsync(airQualityUrl);
                CurrentAirQuality air = CurrentConditionsParser.ParseAirQuality(airQualityJson);
                double pm10 = air.Pm10;
                double pm25 = air.Pm25;

                string pm10Grade = pm10 <= 30 ? "좋음" : pm10 <= 80 ? "보통" : pm10 <= 150 ? "나쁨" : "매우 나쁨";
                string pm25Grade = pm25 <= 15 ? "좋음" : pm25 <= 35 ? "보통" : pm25 <= 75 ? "나쁨" : "매우 나쁨";
                string dialogue = DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.002", placeName) + DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.003", pm10, pm10Grade) + DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.004", pm25, pm25Grade) + DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.005");
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "AirQualityCheck", Dialogue = DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.006", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "AirQualityReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowCurrentAirQualityAsync.007"));
            }
        }

        private async Task ShowWeeklyWeatherAsync(string city)
        {
            await RunInformationRequestAsync("weekly-weather" + ":" + city.Trim(), () => ShowWeeklyWeatherAsyncCore(city));
        }

        private async Task ShowWeeklyWeatherAsyncCore(string city)
        {
            try
            {
                GeocodedPlace? place = await geocodingService.FindAsync(city);
                if (place == null)
                {
                    ShowDialogue(DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.001", city));
                    return;
                }

                string placeName = place.Name;
                string latitudeText = place.LatitudeText;
                string longitudeText = place.LongitudeText;
                string forecastUrl = "https://api.open-meteo.com/v1/forecast" + $"?latitude={latitudeText}&longitude={longitudeText}" + "&daily=weather_code,temperature_2m_max,temperature_2m_min" + "&forecast_days=7&timezone=auto";
                string forecastJson = await weatherHttpClient.GetStringAsync(forecastUrl);
                List<string> forecastLines = new List<string>();
                foreach (DailyForecast forecast in DailyForecastParser.Parse(forecastJson))
                {
                    forecastLines.Add($"{forecast.Date:MM/dd}: {DescribeWeatherCode(forecast.WeatherCode)}, " +
                        DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.002", forecast.MinimumTemperature, forecast.MaximumTemperature));
                }

                string dialogue = DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.003", placeName) + string.Join("\n", forecastLines) + DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.004");
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeeklyWeatherCheck", Dialogue = DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.005", city), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "WeeklyWeatherReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ShowWeeklyWeatherAsync.006"));
            }
        }

        private string DescribeWeatherCode(int code)
        {
            if (code == 0)
                return DialogueCatalog.Text("main.DescribeWeatherCode.001");
            if (code >= 1 && code <= 3)
                return DialogueCatalog.Text("main.DescribeWeatherCode.002");
            if (code == 45 || code == 48)
                return DialogueCatalog.Text("main.DescribeWeatherCode.003");
            if ((code >= 51 && code <= 67) || (code >= 80 && code <= 82))
                return DialogueCatalog.Text("main.DescribeWeatherCode.004");
            if ((code >= 71 && code <= 77) || code == 85 || code == 86)
                return DialogueCatalog.Text("main.DescribeWeatherCode.005");
            if (code >= 95 && code <= 99)
                return DialogueCatalog.Text("main.DescribeWeatherCode.006");
            return DialogueCatalog.Text("main.DescribeWeatherCode.007");
        }

        private async Task ConvertCurrencyAsync(string requestText)
        {
            CurrencyRequestError error = CurrencyRequestParser.Parse(requestText, out var request);
            if (error != CurrencyRequestError.None)
            {
                ShowDialogue(DialogueCatalog.Text(error == CurrencyRequestError.Amount
                    ? "main.ConvertCurrencyAsync.003" : "main.ConvertCurrencyAsync.002"));
                return;
            }
            await RunInformationRequestAsync(request!.Key, () => ConvertCurrencyAsyncCore(requestText, request));
        }

        private async Task ConvertCurrencyAsyncCore(string requestText, CurrencyRequest request)
        {
            try
            {
                decimal amount = request.Amount;
                string currencyCode = request.Code;
                string currencyName = request.Name;
                string url = $"https://api.frankfurter.dev/v2/rate/{currencyCode.ToLowerInvariant()}/krw";
                string json = await weatherHttpClient.GetStringAsync(url);
                decimal rate;
                string rateDate;
                using (JsonDocument document = JsonDocument.Parse(json))
                {
                    JsonElement root = document.RootElement;
                    rate = root.GetProperty("rate").GetDecimal();
                    rateDate = root.GetProperty("date").GetString() ?? "";
                }

                decimal convertedAmount = amount * rate;
                string dialogue = DialogueCatalog.Text("main.ConvertCurrencyAsync.004", rateDate, amount, currencyName) + DialogueCatalog.Text("main.ConvertCurrencyAsync.005", convertedAmount);
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "CurrencyConversion", Dialogue = DialogueCatalog.Text("main.ConvertCurrencyAsync.006", requestText), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "CurrencyReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.ConvertCurrencyAsync.007"));
            }
        }

        private async Task SearchWikipediaAsync(string searchTerm)
        {
            await RunInformationRequestAsync("wikipedia:" + searchTerm.Trim(), () => SearchWikipediaAsyncCore(searchTerm));
        }

        private async Task SearchWikipediaAsyncCore(string searchTerm)
        {
            try
            {
                string encodedTerm = Uri.EscapeDataString(searchTerm);
                string searchUrl = $"https://ko.wikipedia.org/w/rest.php/v1/search/page?q={encodedTerm}&limit=1";
                string searchJson = await GetWikipediaJsonAsync(searchUrl);
                string title;
                string pageKey;
                using (JsonDocument document = JsonDocument.Parse(searchJson))
                {
                    JsonElement pages = document.RootElement.GetProperty("pages");
                    if (pages.GetArrayLength() == 0)
                    {
                        ShowDialogue(DialogueCatalog.Text("main.SearchWikipediaAsync.001", searchTerm));
                        return;
                    }

                    JsonElement page = pages[0];
                    title = page.GetProperty("title").GetString() ?? searchTerm;
                    pageKey = page.GetProperty("key").GetString() ?? title;
                }

                string encodedPageKey = Uri.EscapeDataString(pageKey);
                string summaryUrl = $"https://ko.wikipedia.org/api/rest_v1/page/summary/{encodedPageKey}";
                string summaryJson = await GetWikipediaJsonAsync(summaryUrl);
                string extract;
                using (JsonDocument document = JsonDocument.Parse(summaryJson))
                {
                    JsonElement root = document.RootElement;
                    if (root.TryGetProperty("title", out JsonElement titleElement))
                    {
                        title = titleElement.GetString() ?? title;
                    }

                    extract = root.TryGetProperty("extract", out JsonElement extractElement) ? extractElement.GetString() ?? "" : "";
                }

                extract = System.Net.WebUtility.HtmlDecode(extract).Trim();
                if (string.IsNullOrWhiteSpace(extract))
                {
                    extract = DialogueCatalog.Text("main.SearchWikipediaAsync.002");
                }

                DateTime searchCheckedAt = DateTime.Now;
                memory.LastInformationSearchTerm = searchTerm;
                memory.LastInformationSearchTitle = title;
                memory.LastInformationSearchExtract = extract;
                memory.LastInformationSearchAt = searchCheckedAt;
                string dialogue = DialogueCatalog.Text("main.SearchWikipediaAsync.003", title, extract) + DialogueCatalog.Text("main.SearchWikipediaAsync.004", searchCheckedAt) + DialogueCatalog.Text("main.SearchWikipediaAsync.005");
                DateTime now = DateTime.Now;
                memory.History.Add(new DialogueRecord { Time = now, EventName = "EncyclopediaSearch", Dialogue = DialogueCatalog.Text("main.SearchWikipediaAsync.006", searchTerm), Expression = "normal" });
                memory.History.Add(new DialogueRecord { Time = now, EventName = "EncyclopediaReply", Dialogue = dialogue, Expression = "normal" });
                memory.LastDialogue = dialogue;
                memory.InteractionCount++;
                SaveMemory();
                SetCharacterImage("normal");
                ShowDialogue(dialogue);
            }
            catch (Exception)
            {
                ShowDialogue(DialogueCatalog.Text("main.SearchWikipediaAsync.007"));
            }
        }

        private async Task<string> GetWikipediaJsonAsync(string url)
        {
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.UserAgent.ParseAdd("NanikaWpf/1.0");
                using (HttpResponseMessage response = await weatherHttpClient.SendAsync(request))
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsStringAsync();
                }
            }
        }

    }
}
