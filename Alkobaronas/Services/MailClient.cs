using System.Net.Http.Json;

namespace Alkobaronas.Services
{
    /// <summary>Talks to the separate MailService project over HTTP.</summary>
    public class MailClient
    {
        private readonly HttpClient _http;

        public MailClient(HttpClient http) => _http = http;

        /// <summary>Returns true if the mail service accepted and sent the email.</summary>
        public async Task<bool> SendAsync(string to, string subject, string message, string? link = null)
        {
            try
            {
                var resp = await _http.PostAsJsonAsync("send", new { to, subject, message, link });
                return resp.IsSuccessStatusCode;
            }
            catch (HttpRequestException)
            {
                return false; // mail service not running
            }
            catch (TaskCanceledException)
            {
                return false; // timeout
            }
        }
    }
}