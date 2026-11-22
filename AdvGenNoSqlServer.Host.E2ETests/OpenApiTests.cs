// Copyright (c) 2026 AdvanGeneration Pty. Ltd.
// Licensed under the MIT License.
// See LICENSE.txt for license information.

using System.Text.Json;

namespace AdvGenNoSqlServer.Host.E2ETests;

/// <summary>
/// Verifies the agent-discoverable OpenAPI surface: document served, JWT bearer security
/// declared, anonymous operations opted out, paths/operationIds/summaries present, Swagger UI
/// available in Development.
/// </summary>
public class OpenApiTests : IClassFixture<HostE2EFixture>
{
    private readonly HostE2EFixture _fixture;

    public OpenApiTests(HostE2EFixture fixture)
    {
        _fixture = fixture;
    }

    private async Task<JsonDocument> GetDocumentAsync()
    {
        using var http = _fixture.NewRestClient();
        var response = await http.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OpenApi_Document_DeclaresBearerSecurity()
    {
        using var doc = await GetDocumentAsync();
        var root = doc.RootElement;

        Assert.Equal("AdvGenNoSQL Server API", root.GetProperty("info").GetProperty("title").GetString());

        var bearer = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.Equal("JWT", bearer.GetProperty("bearerFormat").GetString());

        Assert.True(root.GetProperty("security").GetArrayLength() > 0, "Global security requirement missing");
    }

    [Fact]
    public async Task OpenApi_CoversCorePaths_WithCorrectSecurity()
    {
        using var doc = await GetDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        foreach (var path in new[]
        {
            "/api/auth/login", "/api/stats", "/api/databases", "/api/collections",
            "/api/collections/{name}/documents", "/api/collections/{name}/documents/{id}",
            "/api/users", "/health"
        })
        {
            Assert.True(paths.TryGetProperty(path, out _), $"Missing path {path}");
        }

        var login = paths.GetProperty("/api/auth/login").GetProperty("post");
        Assert.False(login.TryGetProperty("security", out var loginSecurity) && loginSecurity.GetArrayLength() > 0,
            "Login must be anonymous");

        var stats = paths.GetProperty("/api/stats").GetProperty("get");
        Assert.True(stats.GetProperty("security").GetArrayLength() > 0, "Stats must require bearer auth");
    }

    [Fact]
    public async Task OpenApi_Operations_HaveIdsAndSummaries()
    {
        using var doc = await GetDocumentAsync();
        var stats = doc.RootElement.GetProperty("paths").GetProperty("/api/stats").GetProperty("get");

        Assert.Equal("GET_api_stats", stats.GetProperty("operationId").GetString());
        Assert.False(string.IsNullOrEmpty(stats.GetProperty("summary").GetString()));
    }

    [Fact]
    public async Task SwaggerUi_AvailableInDevelopment()
    {
        using var http = _fixture.NewRestClient();
        var response = await http.GetAsync("/swagger/index.html");
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("swagger", html, StringComparison.OrdinalIgnoreCase);
    }
}