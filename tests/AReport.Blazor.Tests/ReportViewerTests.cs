using AReport.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace AReport.Blazor.Tests;

public class ReportViewerTests
{
    [Fact]
    public async Task Prerender_with_a_report_does_not_invoke_browser_interop()
    {
        var browser = new FakeBrowser();
        await using var services = Services(browser);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<ReportViewer>(Parameters(Report("initial")));
            return output.ToHtmlString();
        });

        Assert.Contains("initial.pdf", html);
        Assert.DoesNotContain("<iframe", html);
        Assert.Empty(browser.Created);
    }

    [Fact]
    public async Task Interactive_render_updates_and_revokes_urls()
    {
        var browser = new FakeBrowser();
        await using var services = Services(browser);
        await using var renderer = new InteractiveRenderer(services);
        var first = Report("first");
        var second = Report("second");

        await renderer.RenderAsync(first);
        Assert.Equal([first], browser.Created);
        Assert.Contains("blob:first", await renderer.AttributeValuesAsync());

        await renderer.RenderAsync(second);
        Assert.Equal([first, second], browser.Created);
        Assert.Equal(["blob:first"], browser.Revoked);
        Assert.Contains("blob:second", await renderer.AttributeValuesAsync());
        Assert.DoesNotContain("blob:first", await renderer.AttributeValuesAsync());

        await renderer.RenderAsync(null);
        Assert.Equal(["blob:first", "blob:second"], browser.Revoked);
        Assert.DoesNotContain("blob:second", await renderer.AttributeValuesAsync());
    }

    [Fact]
    public async Task Report_changed_during_interop_discards_stale_url()
    {
        var browser = new FakeBrowser { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var services = Services(browser);
        await using var renderer = new InteractiveRenderer(services);
        var first = Report("first");
        var second = Report("second");

        await renderer.RenderAsync(first);
        await renderer.RenderAsync(second);
        browser.Pending.SetResult("blob:first");
        await browser.SecondCreation.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await renderer.DrainAsync();

        Assert.Equal([first, second], browser.Created);
        Assert.Equal(["blob:first"], browser.Revoked);
        Assert.Contains("blob:second", await renderer.AttributeValuesAsync());
    }

    [Fact]
    public async Task Disposal_during_interop_revokes_the_eventual_url()
    {
        var browser = new FakeBrowser { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var services = Services(browser);
        await using var renderer = new InteractiveRenderer(services);

        await renderer.RenderAsync(Report("first"));
        await renderer.RemoveAsync();
        browser.Pending.SetResult("blob:first");
        await browser.Revocation.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await renderer.DrainAsync();

        Assert.Equal(["blob:first"], browser.Revoked);
        Assert.Single(browser.Created);
    }

    [Fact]
    public async Task Disposal_after_disconnect_does_not_throw()
    {
        var browser = new FakeBrowser { DisconnectedOnRevoke = true };
        await using var services = Services(browser);
        await using var renderer = new InteractiveRenderer(services);
        await renderer.RenderAsync(Report("first"));
        await renderer.RemoveAsync();
        Assert.Equal(["blob:first"], browser.Revoked);
    }

    private static ReportResult Report(string name) => new([1, 2, 3], name + ".pdf", "application/pdf", 1, []);

    private static ParameterView Parameters(ReportResult? report) =>
        ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(ReportViewer.Report)] = report });

    private static ServiceProvider Services(FakeBrowser browser) => new ServiceCollection()
        .AddLogging()
        .AddSingleton<IReportBrowser>(browser)
        .BuildServiceProvider();

    private sealed class FakeBrowser : IReportBrowser
    {
        public List<ReportResult> Created { get; } = [];
        public List<string> Revoked { get; } = [];
        public TaskCompletionSource<string>? Pending { get; init; }
        public TaskCompletionSource SecondCreation { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Revocation { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool DisconnectedOnRevoke { get; init; }

        public ValueTask<string> CreateUrlAsync(ReportResult report)
        {
            Created.Add(report);
            if (Created.Count == 1 && Pending is not null) return new(Pending.Task);
            SecondCreation.TrySetResult();
            return ValueTask.FromResult("blob:" + Path.GetFileNameWithoutExtension(report.FileName));
        }

        public ValueTask RevokeUrlAsync(string url)
        {
            Revoked.Add(url);
            Revocation.TrySetResult();
            if (DisconnectedOnRevoke) throw new JSDisconnectedException("Circuit disconnected");
            return ValueTask.CompletedTask;
        }

        public ValueTask DownloadAsync(ReportResult report) => ValueTask.CompletedTask;
        public ValueTask DownloadAsync(byte[] content, string fileName, string contentType = "application/pdf") => ValueTask.CompletedTask;
    }

#pragma warning disable BL0006
    private sealed class InteractiveRenderer : Renderer
    {
        private readonly int _componentId;
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        public InteractiveRenderer(IServiceProvider services) : base(services, NullLoggerFactory.Instance)
        {
            _componentId = AssignRootComponentId(InstantiateComponent(typeof(ReportViewer)));
        }

        public Task RenderAsync(ReportResult? report) => Dispatcher.InvokeAsync(() =>
            RenderRootComponentAsync(_componentId, Parameters(report)));

        public Task RemoveAsync() => Dispatcher.InvokeAsync(() => RemoveRootComponent(_componentId));
        public Task DrainAsync() => Dispatcher.InvokeAsync(() => { });

        public Task<string[]> AttributeValuesAsync() => Dispatcher.InvokeAsync(() =>
        {
            var frames = GetCurrentRenderTreeFrames(_componentId);
            return frames.Array.Take(frames.Count)
                .Where(frame => frame.FrameType == RenderTreeFrameType.Attribute && frame.AttributeValue is string)
                .Select(frame => (string)frame.AttributeValue)
                .ToArray();
        });

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
        protected override void HandleException(Exception exception) => throw exception;
    }
#pragma warning restore BL0006
}
