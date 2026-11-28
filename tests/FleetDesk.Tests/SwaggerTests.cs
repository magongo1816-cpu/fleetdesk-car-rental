using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FleetDesk.Tests;

public class SwaggerTests : IDisposable
{
    private readonly TestApp _app = new();
    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task OpenApi_document_lists_every_api_route()
    {
        var doc = JsonDocument.Parse(await _app.Browser().GetStringAsync("/swagger/v1/swagger.json")).RootElement;
        Assert.Equal("FleetDesk API", doc.GetProperty("info").GetProperty("title").GetString());
        var documented = doc.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToHashSet();
        var routes = _app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/').Replace(":int", ""))
            .Where(r => r.StartsWith("/api/"))
            .Select(r => r.TrimEnd('/'))
            .ToHashSet();
        Assert.NotEmpty(routes);
        Assert.All(routes, r => Assert.Contains(r, documented));
        Assert.True(doc.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("csrf", out _));
    }

    [Fact]
    public async Task Swagger_ui_is_served_with_a_relaxed_policy_only_on_its_own_path()
    {
        var ui = await _app.Browser().GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
        Assert.Contains("'unsafe-inline'", ui.Headers.GetValues("Content-Security-Policy").Single());
        var api = await _app.Browser().GetAsync("/api/health");
        Assert.DoesNotContain("unsafe-inline", api.Headers.GetValues("Content-Security-Policy").Single());
    }
}
