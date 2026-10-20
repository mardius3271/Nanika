using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nanika.Services
{
    public sealed record OpenAiReply(string Text, long InputTokens, long OutputTokens);
    /// <summary>
    /// OpenAI Responses API에 일반 대화를 보내고 텍스트 답변을 읽습니다.
    /// </summary>
    public sealed class OpenAiApiClient
    {
        private static readonly HttpClient HttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(45)
        };
        private static readonly Uri ResponsesEndpoint = new("https://api.openai.com/v1/responses");
        public async Task<OpenAiReply> GenerateReplyAsync(string apiKey, string model, string instructions, string conversationInput, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new ArgumentException(DialogueCatalog.Text("api.GenerateReplyAsync.001"), nameof(apiKey));
            if (string.IsNullOrWhiteSpace(model))
                throw new ArgumentException(DialogueCatalog.Text("api.GenerateReplyAsync.002"), nameof(model));
            var body = new
            {
                model = model.Trim(),
                instructions,
                input = conversationInput,
                max_output_tokens = 220,
                store = false
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, ResponsesEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new OpenAiApiException(GetFriendlyError(response.StatusCode, responseJson), response.StatusCode);
            }

            using JsonDocument document = JsonDocument.Parse(responseJson);
            if (!document.RootElement.TryGetProperty("output", out JsonElement output))
            {
                throw new InvalidOperationException(DialogueCatalog.Text("api.GenerateReplyAsync.003"));
            }

            var answer = new StringBuilder();
            foreach (JsonElement item in output.EnumerateArray())
            {
                if (!item.TryGetProperty("type", out JsonElement typeElement) || typeElement.GetString() != "message" || !item.TryGetProperty("content", out JsonElement content))
                {
                    continue;
                }

                foreach (JsonElement part in content.EnumerateArray())
                {
                    if (part.TryGetProperty("type", out JsonElement partType) && partType.GetString() == "output_text" && part.TryGetProperty("text", out JsonElement textElement))
                    {
                        answer.Append(textElement.GetString());
                    }
                }
            }

            string result = answer.ToString().Trim();
            long inputTokens = ReadUsageTokenCount(document.RootElement, "input_tokens");
            long outputTokens = ReadUsageTokenCount(document.RootElement, "output_tokens");
            return new OpenAiReply(result, inputTokens, outputTokens);
        }

        private static long ReadUsageTokenCount(JsonElement root, string propertyName)
        {
            return root.TryGetProperty("usage", out JsonElement usage) && usage.TryGetProperty(propertyName, out JsonElement tokenCount) && tokenCount.TryGetInt64(out long value) ? Math.Max(0, value) : 0;
        }

        /// <summary>
        /// 모델 조회 API로 키와 모델 접근 권한을 확인합니다.
        /// 텍스트 생성을 요청하지 않으므로 모델 답변 생성 사용량은 발생하지 않습니다.
        /// </summary>
        public async Task VerifyModelAccessAsync(string apiKey, string model, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new ArgumentException(DialogueCatalog.Text("api.VerifyModelAccessAsync.001"), nameof(apiKey));
            if (string.IsNullOrWhiteSpace(model))
                throw new ArgumentException(DialogueCatalog.Text("api.VerifyModelAccessAsync.002"), nameof(model));
            string escapedModel = Uri.EscapeDataString(model.Trim());
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.openai.com/v1/models/{escapedModel}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            using HttpResponseMessage response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.IsSuccessStatusCode)
                return;
            string responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new OpenAiApiException(GetFriendlyError(response.StatusCode, responseJson), response.StatusCode);
        }

        private static string GetFriendlyError(HttpStatusCode statusCode, string responseJson)
        {
            string? apiMessage = null;
            string? apiCode = null;
            try
            {
                using JsonDocument document = JsonDocument.Parse(responseJson);
                if (document.RootElement.TryGetProperty("error", out JsonElement error))
                {
                    if (error.TryGetProperty("message", out JsonElement message))
                    {
                        apiMessage = message.GetString();
                    }

                    if (error.TryGetProperty("code", out JsonElement code))
                    {
                        apiCode = code.ValueKind == JsonValueKind.String ? code.GetString() : code.ToString();
                    }
                }
            }
            catch (JsonException)
            {
            // 오류 본문이 JSON이 아닌 경우 아래의 안내 문구를 사용합니다.
            }

            string standardMessage = statusCode switch
            {
                HttpStatusCode.Unauthorized => DialogueCatalog.Text("api.GetFriendlyError.001"),
                HttpStatusCode.Forbidden => DialogueCatalog.Text("api.GetFriendlyError.002"),
                HttpStatusCode.NotFound => DialogueCatalog.Text("api.GetFriendlyError.003"),
                HttpStatusCode.TooManyRequests => DialogueCatalog.Text("api.GetFriendlyError.004"),
                _ => DialogueCatalog.Text("api.GetFriendlyError.005", (int)statusCode)};
            string detail = string.IsNullOrWhiteSpace(apiCode) ? "" : DialogueCatalog.Text("api.GetFriendlyError.006", apiCode);
            if (!string.IsNullOrWhiteSpace(apiMessage))
            {
                detail += DialogueCatalog.Text("api.GetFriendlyError.007", apiMessage);
            }

            return standardMessage + detail;
        }
    }

    public sealed class OpenAiApiException : Exception
    {
        public HttpStatusCode StatusCode { get; }

        public OpenAiApiException(string message, HttpStatusCode statusCode) : base(message)
        {
            StatusCode = statusCode;
        }
    }
}