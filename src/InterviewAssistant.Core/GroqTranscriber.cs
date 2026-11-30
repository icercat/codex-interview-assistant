using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
namespace InterviewAssistant.Core;
public sealed class SpeechApiException(string message) : Exception(message);
public sealed class GroqTranscriber
{
    private readonly HttpClient client;
    private readonly TimeSpan timeout;
    private readonly int maxAttempts;
    public GroqTranscriber(HttpClient client, TimeSpan? requestTimeout = null, int maxAttempts = 2) { this.client = client; timeout = requestTimeout ?? TimeSpan.FromSeconds(30); this.maxAttempts = Math.Clamp(maxAttempts, 1, 2); }
    public async Task<string> TranscribeAsync(byte[] wav, AppSettings settings, string key, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(timeout);
        try { return await TranscribeCoreAsync(wav, settings, key, deadline.Token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new SpeechApiException("語音服務回應逾時，請檢查網路後重試。"); }
    }
    private async Task<string> TranscribeCoreAsync(byte[] wav, AppSettings settings, string key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(key)) throw new SpeechApiException("請先在『聽寫』儲存 Groq API 金鑰。");
        var url = EndpointPolicy.TranscriptionUrl(settings.ApiBaseUrl);
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());
            using var form = new MultipartFormDataContent();
            var audio = new ByteArrayContent(wav); audio.Headers.ContentType = new("audio/wav");
            form.Add(audio, "file", "audio.wav"); form.Add(new StringContent(settings.SpeechModel), "model");
            form.Add(new StringContent("json"), "response_format");
            if (!string.IsNullOrWhiteSpace(settings.SpeechLanguage)) form.Add(new StringContent(settings.SpeechLanguage), "language");
            request.Content = form;
            HttpResponseMessage response;
            try { response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token); }
            catch (HttpRequestException) { throw new SpeechApiException("語音服務連線失敗，請檢查網路與 API 網址後重試。"); }
            using (response)
            {
                if ((response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500) && attempt + 1 < maxAttempts)
                {
                    var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(1);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds, 0, 3)), token); continue;
                }
                if (!response.IsSuccessStatusCode) throw new SpeechApiException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => "語音 API 金鑰無效，請重新設定金鑰。",
                    HttpStatusCode.Forbidden => "語音 API 沒有使用此模型的權限，請檢查 Groq 帳戶。",
                    HttpStatusCode.TooManyRequests => "Groq 用量或請求頻率已達上限，請稍後重試。",
                    _ => $"語音服務回傳 HTTP {(int)response.StatusCode}，請檢查模型、網址及服務狀態。"
                });
                using var stream = await response.Content.ReadAsStreamAsync(token);
                using var body = new MemoryStream();
                var buffer = new byte[8192]; int read;
                while ((read = await stream.ReadAsync(buffer, token)) > 0)
                { if (body.Length + read > 2_000_000) throw new SpeechApiException("語音服務回應過大，已停止處理。"); await body.WriteAsync(buffer.AsMemory(0, read), token); }
                try
                {
                    using var json = JsonDocument.Parse(Encoding.UTF8.GetString(body.ToArray()));
                    if (json.RootElement.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String) return text.GetString()!.Trim();
                } catch (JsonException) { }
                throw new SpeechApiException("語音服務回應格式不符，請確認使用相容的轉錄端點。");
            }
        }
        throw new SpeechApiException("語音轉錄失敗。");
    }
}
