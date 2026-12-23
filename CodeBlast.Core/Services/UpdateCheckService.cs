using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CodeBlast.Core.Services;

public enum UpdateCheckStatus
{
    UpToDate,
    UpdateAvailable,
    Error
}

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string CurrentVersion,
    string? LatestVersion = null,
    string? ReleaseUrl = null,
    string? Message = null);

/// <summary>Verificación manual de la última versión publicada en GitHub (sin llamadas automáticas).</summary>
public sealed class UpdateCheckService
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/FrkL81/CodeBlast/releases/latest";
    public const string AllowedReleasePrefix = "https://github.com/FrkL81/CodeBlast/";

    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly HttpClient _httpClient;

    public UpdateCheckService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(Version currentVersion, CancellationToken ct = default)
    {
        var currentNormalized = Normalize(currentVersion);
        var currentLabel = currentNormalized.ToString();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            request.Headers.UserAgent.ParseAdd($"CodeBlast/{currentLabel}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await _httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                var message = code switch
                {
                    403 => "Se alcanzó el límite de peticiones de GitHub. Inténtalo más tarde.",
                    404 => "No se encontraron releases publicados.",
                    _ => $"GitHub respondió con el código {code}. Inténtalo más tarde."
                };
                return new UpdateCheckResult(UpdateCheckStatus.Error, currentLabel, Message: message);
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            string? tagName = null;
            string? htmlUrl = null;

            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String) continue;
                if (property.Name.Equals("tag_name", StringComparison.OrdinalIgnoreCase))
                    tagName = property.Value.GetString();
                else if (property.Name.Equals("html_url", StringComparison.OrdinalIgnoreCase))
                    htmlUrl = property.Value.GetString();
            }

            if (!TryParseVersion(tagName, out var latest))
                return new UpdateCheckResult(UpdateCheckStatus.Error, currentLabel,
                    Message: "La versión publicada no tiene un formato válido.");

            if (latest > currentNormalized)
            {
                if (!IsAllowedReleaseUrl(htmlUrl))
                    return new UpdateCheckResult(UpdateCheckStatus.Error, currentLabel,
                        Message: "La URL del release no es válida o no pertenece al repositorio oficial.");

                var latestLabel = $"v{latest.Major}.{latest.Minor}.{latest.Build}";
                return new UpdateCheckResult(
                    UpdateCheckStatus.UpdateAvailable,
                    currentLabel,
                    latestLabel,
                    htmlUrl,
                    $"Nueva versión disponible: {latestLabel}");
            }

            return new UpdateCheckResult(UpdateCheckStatus.UpToDate, currentLabel,
                Message: "Estás usando la última versión.");
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, currentLabel,
                Message: "La comprobación tardó demasiado o se canceló. Inténtalo de nuevo.");
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, currentLabel,
                Message: "No se pudo conectar con GitHub. Comprueba tu conexión a Internet.");
        }
        catch (JsonException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Error, currentLabel,
                Message: "La respuesta de GitHub no es válida.");
        }
    }

    /// <summary>Normaliza etiquetas como "v1.2.1-beta.1" o "1.2.0+build.5" a 3 componentes.</summary>
    public static bool TryParseVersion(string? raw, out Version parsed)
    {
        parsed = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var text = raw.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];

        var cut = text.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) text = text[..cut];
        if (string.IsNullOrWhiteSpace(text)) return false;

        if (!Version.TryParse(text, out var version)) return false;
        parsed = Normalize(version);
        return true;
    }

    public static bool IsAllowedReleaseUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
        return trimmed.StartsWith(AllowedReleasePrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static Version Normalize(Version version)
        => new(Math.Max(0, version.Major), Math.Max(0, version.Minor), Math.Max(0, version.Build));
}
