using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace AReport.Designer.Services;

/// <summary>A published release that is newer than the running designer.</summary>
/// <param name="Version">The release version, for example 1.2.0.</param>
/// <param name="Tag">The Git tag, for example v1.2.0.</param>
/// <param name="PageUrl">The release page ("what's new").</param>
/// <param name="DownloadUrl">The installer, or the release page when the release has no installer.</param>
/// <param name="HasInstaller">True when <see cref="DownloadUrl"/> points straight at the Windows installer.</param>
/// <param name="PublishedAt">When the release was published, if known.</param>
public sealed record UpdateInfo(Version Version, string Tag, string PageUrl, string DownloadUrl, bool HasInstaller, DateTimeOffset? PublishedAt);

public enum UpdateCheckStatus { UpToDate, UpdateAvailable, Failed }

public sealed record UpdateCheckResult(UpdateCheckStatus Status, UpdateInfo? Update = null);

public interface IUpdateChecker
{
    /// <summary>Asks where the latest release stands compared with <paramref name="current"/>. Never throws for network problems.</summary>
    Task<UpdateCheckResult> CheckAsync(Version current, CancellationToken cancellationToken = default);
}

public static class AppVersion
{
    /// <summary>Reads "1.2.3", "v1.2.3" or "1.2.3+abc123". A "-beta" style suffix is accepted too; only the numbers count.</summary>
    public static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var cleaned = text.Trim().TrimStart('v', 'V');
        var end = cleaned.IndexOfAny(['+', '-', ' ']);
        if (end >= 0) cleaned = cleaned[..end];
        return Version.TryParse(cleaned, out var version) ? version : null;
    }

    /// <summary>Always three numbers: 1.2.0.</summary>
    public static string Format(Version version) => $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";

    public static bool IsNewer(Version candidate, Version current) =>
        Normalize(candidate).CompareTo(Normalize(current)) > 0;

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}

/// <summary>Reads the latest published (not draft, not pre-release) release of a GitHub repository.</summary>
public sealed class GitHubUpdateChecker(HttpClient http, string owner = "mirza-developer", string repository = "A-Report") : IUpdateChecker
{
    public async Task<UpdateCheckResult> CheckAsync(Version current, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{owner}/{repository}/releases/latest");
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("A-Report-Designer", AppVersion.Format(current)));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return new UpdateCheckResult(UpdateCheckStatus.Failed);

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return Evaluate(json, current);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return new UpdateCheckResult(UpdateCheckStatus.Failed);
        }
    }

    /// <summary>Turns the GitHub "latest release" JSON into a result. Public so it can be tested without a network.</summary>
    public static UpdateCheckResult Evaluate(string json, Version current)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new UpdateCheckResult(UpdateCheckStatus.Failed);
            if (IsTrue(root, "draft") || IsTrue(root, "prerelease")) return new UpdateCheckResult(UpdateCheckStatus.UpToDate);

            var tag = Text(root, "tag_name");
            var version = AppVersion.Parse(tag);
            if (tag is null || version is null) return new UpdateCheckResult(UpdateCheckStatus.Failed);
            if (!AppVersion.IsNewer(version, current)) return new UpdateCheckResult(UpdateCheckStatus.UpToDate);

            var page = SafeUrl(Text(root, "html_url")) ?? "https://github.com/mirza-developer/A-Report/releases";
            var installer = FindInstaller(root);
            DateTimeOffset? published = DateTimeOffset.TryParse(Text(root, "published_at"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) ? when : null;

            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable,
                new UpdateInfo(version, tag, page, installer ?? page, installer is not null, published));
        }
        catch (JsonException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed);
        }
    }

    // The Windows installer is "AReport.Designer-<version>-win-x64-setup.exe"; the zip is the fallback.
    private static string? FindInstaller(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string? zip = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = Text(asset, "name");
            var url = SafeUrl(Text(asset, "browser_download_url"));
            if (name is null || url is null) continue;
            if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase)) return url;
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && name.Contains("win-x64", StringComparison.OrdinalIgnoreCase)) zip ??= url;
        }
        return zip;
    }

    /// <summary>Only https links on github.com are ever opened.</summary>
    private static string? SafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase))
            ? uri.AbsoluteUri
            : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsTrue(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
