using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dispatcher;
using Dispatcher.Microservices;

var builder = WebApplication.CreateBuilder(args);
var directory = builder.Configuration["directory-url"] ?? "http://127.0.0.1:5181";
var tasks = builder.Configuration["tasks-url"] ?? "http://127.0.0.1:5182";
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
json.Converters.Add(new JsonStringEnumConverter());
builder.Services.AddHttpClient("directory", client => Setup(client, directory));
builder.Services.AddHttpClient("tasks", client => Setup(client, tasks));
var app = builder.Build();
app.MapGet("/health", () => new { service = "summary" });
app.MapGet("/summary/{departmentId:int}", async (int departmentId, IHttpClientFactory factory, CancellationToken token) =>
{
    try
    {
        using var response = await factory.CreateClient("directory").GetAsync($"/departments/{departmentId}", token);
        if (response.StatusCode == HttpStatusCode.NotFound) return Results.NotFound("Отдел не найден.");
        response.EnsureSuccessStatusCode();
        var department = await response.Content.ReadFromJsonAsync<DepartmentRow>(json, token);
        var rows = await factory.CreateClient("tasks").GetFromJsonAsync<TaskItem[]>($"/tasks?departmentId={departmentId}", json, token);
        if (department is null || rows is null) return Unavailable();
        return Results.Ok(new SummaryResponse(department, TaskRules.Summarize(departmentId, rows, DateTimeOffset.UtcNow)));
    }
    catch (HttpRequestException) { return Unavailable(); }
    catch (JsonException) { return Unavailable(); }
    catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Unavailable(); }
});
app.Run();

static void Setup(HttpClient client, string url)
{
    client.BaseAddress = new Uri(url);
    client.Timeout = TimeSpan.FromSeconds(4);
}
static IResult Unavailable() => Results.Problem("Сервис справочника или задач временно недоступен.", statusCode: 502);
