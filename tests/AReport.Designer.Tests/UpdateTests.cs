using System.Net;
using AReport.Designer.Services;

namespace AReport.Designer.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("V2.0.0", "2.0.0")]
    [InlineData("1.1.0+4c3f4a8", "1.1.0")]
    [InlineData("1.3.0-beta.1", "1.3.0")]
    [InlineData(" 1.4 ", "1.4")]
    public void Parse_reads_release_tags_and_build_versions(string text, string expected) =>
        Assert.Equal(expected, AppVersion.Parse(text)!.ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v")]
    public void Parse_rejects_text_that_is_not_a_version(string? text) => Assert.Null(AppVersion.Parse(text));

    [Fact]
    public void Format_always_shows_three_numbers() =>
        Assert.Equal("1.4.0", AppVersion.Format(new Version(1, 4)));

    [Fact]
    public void A_two_part_and_a_three_part_version_compare_as_equal_not_newer()
    {
        Assert.False(AppVersion.IsNewer(new Version(1, 1), new Version(1, 1, 0)));
        Assert.False(AppVersion.IsNewer(new Version(1, 1, 0, 0), new Version(1, 1, 0)));
        Assert.True(AppVersion.IsNewer(new Version(1, 1, 1), new Version(1, 1, 0)));
        Assert.True(AppVersion.IsNewer(new Version(2, 0, 0), new Version(1, 9, 9)));
        Assert.False(AppVersion.IsNewer(new Version(1, 0, 9), new Version(1, 1, 0)));
    }
}

public class GitHubUpdateCheckerTests
{
    private static readonly Version Current = new(1, 1, 0);

    private static string Release(string tag = "v1.2.0", bool draft = false, bool prerelease = false, string? assets = null) => $$"""
        {
          "tag_name": "{{tag}}",
          "html_url": "https://github.com/mirza-developer/A-Report/releases/tag/{{tag}}",
          "draft": {{(draft ? "true" : "false")}},
          "prerelease": {{(prerelease ? "true" : "false")}},
          "published_at": "2026-12-01T10:30:00Z",
          "assets": {{assets ?? """
            [
              { "name": "AReport.Designer-1.2.0-win-x64.zip", "browser_download_url": "https://github.com/mirza-developer/A-Report/releases/download/v1.2.0/AReport.Designer-1.2.0-win-x64.zip" },
              { "name": "AReport.Designer-1.2.0-win-x64-setup.exe", "browser_download_url": "https://github.com/mirza-developer/A-Report/releases/download/v1.2.0/AReport.Designer-1.2.0-win-x64-setup.exe" }
            ]
            """}}
        }
        """;

    [Fact]
    public void A_newer_release_is_offered_with_its_installer()
    {
        var result = GitHubUpdateChecker.Evaluate(Release(), Current);

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        var update = result.Update!;
        Assert.Equal(new Version(1, 2, 0), update.Version);
        Assert.Equal("v1.2.0", update.Tag);
        Assert.True(update.HasInstaller);
        Assert.EndsWith("AReport.Designer-1.2.0-win-x64-setup.exe", update.DownloadUrl);
        Assert.EndsWith("/releases/tag/v1.2.0", update.PageUrl);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 30, 0, TimeSpan.Zero), update.PublishedAt);
    }

    [Fact]
    public void The_same_or_an_older_release_is_up_to_date()
    {
        Assert.Equal(UpdateCheckStatus.UpToDate, GitHubUpdateChecker.Evaluate(Release("v1.1.0"), Current).Status);
        Assert.Equal(UpdateCheckStatus.UpToDate, GitHubUpdateChecker.Evaluate(Release("v1.0.5"), Current).Status);
        Assert.Null(GitHubUpdateChecker.Evaluate(Release("v1.1.0"), Current).Update);
    }

    [Fact]
    public void Drafts_and_pre_releases_are_never_offered()
    {
        Assert.Equal(UpdateCheckStatus.UpToDate, GitHubUpdateChecker.Evaluate(Release(draft: true), Current).Status);
        Assert.Equal(UpdateCheckStatus.UpToDate, GitHubUpdateChecker.Evaluate(Release(prerelease: true), Current).Status);
    }

    [Fact]
    public void Without_an_installer_the_zip_is_used_and_without_assets_the_release_page()
    {
        var zipOnly = GitHubUpdateChecker.Evaluate(Release(assets: """
            [ { "name": "AReport.Designer-1.2.0-win-x64.zip", "browser_download_url": "https://github.com/x/y/releases/download/v1.2.0/AReport.Designer-1.2.0-win-x64.zip" } ]
            """), Current).Update!;
        Assert.True(zipOnly.HasInstaller);
        Assert.EndsWith("win-x64.zip", zipOnly.DownloadUrl);

        var none = GitHubUpdateChecker.Evaluate(Release(assets: "[]"), Current).Update!;
        Assert.False(none.HasInstaller);
        Assert.Equal(none.PageUrl, none.DownloadUrl);
    }

    [Fact]
    public void Only_https_github_links_are_ever_used()
    {
        var evil = GitHubUpdateChecker.Evaluate(Release(assets: """
            [ { "name": "AReport.Designer-1.2.0-win-x64-setup.exe", "browser_download_url": "http://evil.example/setup.exe" },
              { "name": "AReport.Designer-1.2.0-win-x64.zip", "browser_download_url": "https://github.com.evil.example/a.zip" } ]
            """), Current).Update!;
        Assert.False(evil.HasInstaller);
        Assert.StartsWith("https://github.com/", evil.DownloadUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"tag_name\": \"latest\"}")]
    public void Unreadable_answers_are_a_quiet_failure(string json) =>
        Assert.Equal(UpdateCheckStatus.Failed, GitHubUpdateChecker.Evaluate(json, Current).Status);

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            return Task.FromResult(respond(request));
        }
    }

    [Fact]
    public async Task The_request_goes_to_the_latest_release_of_the_repository_with_a_user_agent()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Release()) });
        var result = await new GitHubUpdateChecker(new HttpClient(handler)).CheckAsync(Current);

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal("https://api.github.com/repos/mirza-developer/A-Report/releases/latest", handler.Last!.RequestUri!.ToString());
        Assert.Contains("A-Report-Designer", handler.Last.Headers.UserAgent.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]       // GitHub rate limit
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_failed_request_is_a_quiet_failure(HttpStatusCode code)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(code));
        Assert.Equal(UpdateCheckStatus.Failed, (await new GitHubUpdateChecker(new HttpClient(handler)).CheckAsync(Current)).Status);
    }

    [Fact]
    public async Task Being_offline_is_a_quiet_failure()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("no network"));
        Assert.Equal(UpdateCheckStatus.Failed, (await new GitHubUpdateChecker(new HttpClient(handler)).CheckAsync(Current)).Status);
    }
}

public class UpdateViewModelTests : IDisposable
{
    private readonly FakeShell _shell = new();
    private readonly DesignerSettingsStore _settings;
    private static readonly Version Current = new(1, 1, 0);

    public UpdateViewModelTests() => _settings = new DesignerSettingsStore(_shell.Path_("settings.json"));

    public void Dispose() => _shell.Dispose();

    private sealed class FakeChecker(UpdateCheckResult result) : IUpdateChecker
    {
        public int Calls { get; private set; }
        public UpdateCheckResult Result { get; set; } = result;

        public Task<UpdateCheckResult> CheckAsync(Version current, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }

    private sealed class ThrowingChecker : IUpdateChecker
    {
        public Task<UpdateCheckResult> CheckAsync(Version current, CancellationToken cancellationToken = default) => throw new InvalidOperationException("boom");
    }

    private static UpdateInfo Newer(string version = "1.2.0", bool installer = true) => new(
        Version.Parse(version), "v" + version, $"https://github.com/mirza-developer/A-Report/releases/tag/v{version}",
        installer ? $"https://github.com/mirza-developer/A-Report/releases/download/v{version}/AReport.Designer-{version}-win-x64-setup.exe" : $"https://github.com/mirza-developer/A-Report/releases/tag/v{version}",
        installer, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

    private DesignerViewModel Create(IUpdateChecker checker)
    {
        var vm = new DesignerViewModel(_shell, settings: _settings);
        vm.UseUpdateChecker(checker, Current);
        return vm;
    }

    [Fact]
    public async Task A_newer_release_shows_the_banner_with_what_the_person_needs_to_decide()
    {
        var vm = Create(new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer())));
        Assert.False(vm.IsUpdateAvailable);

        await vm.StartupUpdateCheckAsync();

        Assert.True(vm.IsUpdateAvailable);
        Assert.Contains("1.2.0", vm.UpdateTitle);
        Assert.Contains("1.1.0", vm.UpdateDetail);
        Assert.Contains("1 Dec 2026", vm.UpdateDetail);
        Assert.Equal("Download", vm.UpdateDownloadLabel);
        Assert.Equal("Version 1.1.0", vm.VersionLabel);
    }

    [Fact]
    public async Task Up_to_date_or_offline_shows_nothing_at_start_up()
    {
        var upToDate = Create(new FakeChecker(new(UpdateCheckStatus.UpToDate)));
        await upToDate.StartupUpdateCheckAsync();
        Assert.False(upToDate.IsUpdateAvailable);
        Assert.Equal("", upToDate.UpdateTitle);

        var offline = Create(new FakeChecker(new(UpdateCheckStatus.Failed)));
        var before = offline.Status;
        await offline.StartupUpdateCheckAsync();
        Assert.False(offline.IsUpdateAvailable);
        Assert.Equal(before, offline.Status);   // silent
    }

    [Fact]
    public async Task A_checker_that_throws_never_breaks_start_up()
    {
        var vm = Create(new ThrowingChecker());
        await vm.StartupUpdateCheckAsync();
        Assert.False(vm.IsUpdateAvailable);
    }

    [Fact]
    public async Task Switching_the_check_off_means_no_request_is_made()
    {
        var checker = new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer()));
        var vm = Create(checker);
        vm.CheckForUpdatesOnStartup = false;

        await vm.StartupUpdateCheckAsync();

        Assert.Equal(0, checker.Calls);
        Assert.False(vm.IsUpdateAvailable);
        Assert.False(new DesignerViewModel(_shell, settings: _settings).CheckForUpdatesOnStartup);   // remembered
    }

    [Fact]
    public async Task Download_opens_the_installer_in_the_browser_and_hides_the_banner()
    {
        var vm = Create(new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer())));
        await vm.StartupUpdateCheckAsync();

        vm.DownloadUpdateCommand.Execute(null);

        Assert.Equal(["https://github.com/mirza-developer/A-Report/releases/download/v1.2.0/AReport.Designer-1.2.0-win-x64-setup.exe"], _shell.OpenedExternally);
        Assert.False(vm.IsUpdateAvailable);
        Assert.Contains("installer", vm.Status);
    }

    [Fact]
    public async Task A_release_without_an_installer_opens_its_page()
    {
        var vm = Create(new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer(installer: false))));
        await vm.StartupUpdateCheckAsync();
        Assert.Equal("Open download page", vm.UpdateDownloadLabel);

        vm.DownloadUpdateCommand.Execute(null);
        Assert.EndsWith("/releases/tag/v1.2.0", Assert.Single(_shell.OpenedExternally));
    }

    [Fact]
    public async Task If_the_browser_cannot_open_the_person_is_told_and_the_banner_stays()
    {
        var vm = Create(new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer())));
        await vm.StartupUpdateCheckAsync();
        _shell.OpenExternallyFails = new InvalidOperationException("no browser");

        vm.DownloadUpdateCommand.Execute(null);

        Assert.True(vm.IsUpdateAvailable);
        Assert.Contains("releases/tag/v1.2.0", Assert.Single(_shell.Errors).Message);
    }

    [Fact]
    public async Task Release_notes_open_the_release_page_and_keep_the_banner()
    {
        var vm = Create(new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer())));
        await vm.StartupUpdateCheckAsync();

        vm.ViewReleaseNotesCommand.Execute(null);

        Assert.EndsWith("/releases/tag/v1.2.0", Assert.Single(_shell.OpenedExternally));
        Assert.True(vm.IsUpdateAvailable);
    }

    [Fact]
    public async Task Later_hides_the_banner_for_this_run_only()
    {
        var checker = new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer()));
        var vm = Create(checker);
        await vm.StartupUpdateCheckAsync();

        vm.RemindLaterCommand.Execute(null);
        Assert.False(vm.IsUpdateAvailable);

        var nextRun = Create(checker);
        await nextRun.StartupUpdateCheckAsync();
        Assert.True(nextRun.IsUpdateAvailable);
    }

    [Fact]
    public async Task Skip_hides_that_version_for_good_but_a_newer_one_is_still_announced()
    {
        var checker = new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer("1.2.0")));
        var vm = Create(checker);
        await vm.StartupUpdateCheckAsync();
        vm.SkipUpdateCommand.Execute(null);
        Assert.False(vm.IsUpdateAvailable);

        var nextRun = Create(checker);
        await nextRun.StartupUpdateCheckAsync();
        Assert.False(nextRun.IsUpdateAvailable);

        checker.Result = new(UpdateCheckStatus.UpdateAvailable, Newer("1.3.0"));
        var later = Create(checker);
        await later.StartupUpdateCheckAsync();
        Assert.True(later.IsUpdateAvailable);
        Assert.Contains("1.3.0", later.UpdateTitle);
    }

    [Fact]
    public async Task A_manual_check_answers_every_time_and_ignores_a_skipped_version()
    {
        var checker = new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer("1.2.0")));
        var vm = Create(checker);
        await vm.StartupUpdateCheckAsync();
        vm.SkipUpdateCommand.Execute(null);

        await vm.CheckForUpdatesAsync(manual: true);
        Assert.True(vm.IsUpdateAvailable);
        Assert.Equal("Version 1.2.0 is available.", vm.Status);

        checker.Result = new(UpdateCheckStatus.UpToDate);
        await vm.CheckForUpdatesAsync(manual: true);
        Assert.Contains("latest version (1.1.0)", vm.Status);

        checker.Result = new(UpdateCheckStatus.Failed);
        await vm.CheckForUpdatesAsync(manual: true);
        Assert.StartsWith("Could not check for updates", vm.Status);
    }

    [Fact]
    public async Task The_banner_notifies_the_view()
    {
        var vm = Create(new FakeChecker(new(UpdateCheckStatus.UpdateAvailable, Newer())));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.StartupUpdateCheckAsync();

        Assert.Contains(nameof(DesignerViewModel.IsUpdateAvailable), changed);
        Assert.Contains(nameof(DesignerViewModel.UpdateTitle), changed);
    }
}
