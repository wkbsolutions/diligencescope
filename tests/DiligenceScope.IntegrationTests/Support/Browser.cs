using System.Net;
using System.Text.RegularExpressions;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>
/// One user's browser against the test server: keeps cookies, reads the antiforgery token from a page before posting
/// its form, and never follows redirects, so tests see each response as the app sent it.
/// </summary>
public sealed partial class Browser(HttpClient client) : IDisposable
{
    public HttpClient Client => client;

    public async Task<Page> GetAsync(string path)
    {
        using var response = await client.GetAsync(path);
        return await Page.ReadAsync(response);
    }

    /// <summary>GETs <paramref name="formPage"/> (default: <paramref name="path"/>) for its token, then POSTs the form.</summary>
    public async Task<Page> PostFormAsync(string path, IDictionary<string, string> fields, string? formPage = null)
    {
        var form = await GetAsync(formPage ?? path);
        var token = form.AntiforgeryToken
            ?? throw new InvalidOperationException($"No antiforgery token on {formPage ?? path} (status {(int)form.Status}).");
        return await PostWithTokenAsync(path, fields, token);
    }

    public async Task<Page> PostWithTokenAsync(string path, IDictionary<string, string> fields, string? token)
    {
        var values = new Dictionary<string, string>(fields);
        if (token is not null)
        {
            values["__RequestVerificationToken"] = token;
        }

        using var content = new FormUrlEncodedContent(values);
        using var response = await client.PostAsync(path, content);
        return await Page.ReadAsync(response);
    }

    public void Dispose() => client.Dispose();

    public sealed partial record Page(HttpStatusCode Status, string? Location, string Html, HttpResponseMessage Headers)
    {
        public string? AntiforgeryToken =>
            TokenPattern().Match(Html) is { Success: true } match ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;

        /// <summary>The redirect target's path and query, or null if this isn't a redirect.</summary>
        public string? RedirectPath => Location is null
            ? null
            : new Uri(new Uri("https://localhost"), Location).PathAndQuery;

        /// <summary>The page's visible text with HTML entities decoded, for checking messages.</summary>
        public string Text => WebUtility.HtmlDecode(Html);

        public static async Task<Page> ReadAsync(HttpResponseMessage response)
        {
            var html = await response.Content.ReadAsStringAsync();
            var location = response.Headers.Location?.OriginalString;
            return new Page(response.StatusCode, location, html, response);
        }

        [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
        private static partial Regex TokenPattern();
    }
}
