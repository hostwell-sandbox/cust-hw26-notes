// App 2 "notes" - Web Pro tier test app: ASP.NET Core minimal API on .NET 10 + Azure SQL (free offer).
// Routes:
//   GET  /            small HTML page to add/list notes
//   GET  /health      200 without touching the database (App Service health check, Kuma every 60s)
//   GET  /health/db   opens a DB connection (wakes a paused DB) - poll RARELY (see guide: vCore-seconds)
//   GET  /api/info    version (git SHA), slot, storage mode
//   GET  /api/notes   latest 50 notes
//   POST /api/notes   { "text": "..." }  (1-500 chars)
using Notes.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<NotesStore>();
builder.Services.AddProblemDetails();
var app = builder.Build();

app.UseExceptionHandler();
var versionFile = Path.Combine(AppContext.BaseDirectory, "version.txt");
var version = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim()
            : Environment.GetEnvironmentVariable("APP_VERSION") ?? "local";
var started = DateTime.UtcNow;

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/health/db", async (NotesStore store, CancellationToken ct) =>
{
    try
    {
        var ms = await store.PingAsync(ct);
        return Results.Ok(new { status = "ok", database = store.UsesSql ? "sql" : "memory", ms });
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Database health check failed");
        return Results.Json(new { status = "db-unavailable", error = ex.GetType().Name }, statusCode: 503);
    }
});

app.MapGet("/api/info", (NotesStore store) => Results.Ok(new
{
    app = "cust-tst-notes",
    version,
    slot = Environment.GetEnvironmentVariable("SLOT_NAME") ?? "local",
    storage = store.UsesSql ? "azure-sql" : "memory",
    dotnet = Environment.Version.ToString(),
    startedUtc = started
}));

app.MapGet("/api/notes", async (NotesStore store, CancellationToken ct) => Results.Ok(await store.ListAsync(ct)));

app.MapPost("/api/notes", async (NoteIn input, NotesStore store, CancellationToken ct) =>
{
    var text = input.Text?.Trim() ?? "";
    if (text.Length is < 1 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["text"] = ["Text must be 1-500 characters."] });
    var note = await store.AddAsync(text, ct);
    return Results.Created($"/api/notes/{note.Id}", note);
});

app.MapGet("/", () => Results.Content("""
<!doctype html><html lang="en"><head><meta charset="utf-8"><title>Notes on Azure</title>
<meta name="viewport" content="width=device-width,initial-scale=1">
<style>body{font-family:system-ui,sans-serif;max-width:40rem;margin:3rem auto;padding:0 1rem}
li{margin:.3rem 0}small{color:#666}</style></head><body>
<h1>Notes - version B</h1><p id="info"></p>
<form id="f"><input id="t" maxlength="500" required placeholder="Write a note" style="width:70%">
<button>Add</button></form><ul id="list"></ul>
<script>
const esc=s=>s.replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
async function load(){
  const i=await (await fetch('/api/info')).json();
  document.getElementById('info').textContent=`Version ${i.version} | slot ${i.slot} | storage ${i.storage}`;
  const n=await (await fetch('/api/notes')).json();
  document.getElementById('list').innerHTML=n.map(x=>`<li>${esc(x.text)} <small>${x.createdUtc}</small></li>`).join('');
}
document.getElementById('f').onsubmit=async e=>{e.preventDefault();
  await fetch('/api/notes',{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify({text:document.getElementById('t').value})});
  document.getElementById('t').value='';load();};
load();
</script></body></html>
""", "text/html"));

app.Run();

public record NoteIn(string? Text);

// Lets the test project start the app in memory (WebApplicationFactory<Program>).
public partial class Program;
