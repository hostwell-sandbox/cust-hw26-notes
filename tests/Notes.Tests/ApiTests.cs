using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Notes.Tests;

// Runs the real app in memory. SQL_CONNECTION is not set, so the store uses memory.
public class ApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Health_is_ok()
    {
        var r = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Db_health_reports_memory_mode_without_sql()
    {
        var body = await _client.GetFromJsonAsync<Dictionary<string, object>>("/health/db");
        Assert.Equal("memory", body!["database"].ToString());
    }

    [Fact]
    public async Task Can_add_and_list_notes()
    {
        var post = await _client.PostAsJsonAsync("/api/notes", new { text = "hello from test" });
        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        var list = await _client.GetStringAsync("/api/notes");
        Assert.Contains("hello from test", list);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Empty_note_is_rejected(string text)
    {
        var post = await _client.PostAsJsonAsync("/api/notes", new { text });
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
    }

    [Fact]
    public async Task Too_long_note_is_rejected()
    {
        var post = await _client.PostAsJsonAsync("/api/notes", new { text = new string('x', 501) });
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
    }
}
