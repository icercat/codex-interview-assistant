namespace InterviewAssistant.Core;
public static class EndpointPolicy
{
    public static bool IsValid(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
    public static string Normalize(string url)
    {
        if (!IsValid(url)) throw new ArgumentException("API 網址必須是 HTTPS，且不能包含帳密、查詢參數或錨點。");
        return new Uri(url).AbsoluteUri.TrimEnd('/');
    }
    public static string TranscriptionUrl(string url)
    {
        var normalized = Normalize(url);
        return normalized.EndsWith("/audio/transcriptions", StringComparison.Ordinal) ? normalized : normalized + "/audio/transcriptions";
    }
}
