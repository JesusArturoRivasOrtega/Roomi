using System.Net.Http.Headers;
using Newtonsoft.Json.Linq;
using Roomi.Core.Constants;

namespace Roomi.Data.Firebase;

public class FirebaseStorageService
{
    private readonly HttpClient _http;
    private string? _token;

    public FirebaseStorageService(HttpClient http) => _http = http;

    public void SetToken(string? token) => _token = token;

    public async Task<string?> UploadImageAsync(string path, byte[] imageData, string contentType = "image/jpeg")
    {
        try
        {
            var encodedPath = Uri.EscapeDataString(path);
            var url = $"https://firebasestorage.googleapis.com/v0/b/{FirebaseConstants.StorageBucket}/o?name={encodedPath}";

            var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Content = new ByteArrayContent(imageData);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            if (_token != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);

            var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            var data = JObject.Parse(json);
            var downloadToken = data["downloadTokens"]?.ToString();
            if (downloadToken == null) return null;

            return $"https://firebasestorage.googleapis.com/v0/b/{FirebaseConstants.StorageBucket}/o/{encodedPath}?alt=media&token={downloadToken}";
        }
        catch { return null; }
    }

    public async Task<bool> DeleteFileAsync(string path)
    {
        try
        {
            var encodedPath = Uri.EscapeDataString(path);
            var url = $"https://firebasestorage.googleapis.com/v0/b/{FirebaseConstants.StorageBucket}/o/{encodedPath}";
            var request = new HttpRequestMessage(HttpMethod.Delete, url);
            if (_token != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            var response = await _http.SendAsync(request);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }
}
