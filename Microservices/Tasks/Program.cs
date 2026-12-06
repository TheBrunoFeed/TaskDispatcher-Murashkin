using System.Globalization;
using Dispatcher;
using Dispatcher.Microservices;
using Microsoft.Data.Sqlite;
using State = Dispatcher.TaskStatus;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(ApiData.Options.Configure);
var path = Path.GetFullPath(builder.Configuration["db"] ?? "data/lab3-tasks.db");
Directory.CreateDirectory(Path.GetDirectoryName(path)!);
var data = new ServiceDb(path);
data.Execute("""
    CREATE TABLE IF NOT EXISTS tasks (
        id INTEGER PRIMARY KEY AUTOINCREMENT, department_id INTEGER NOT NULL, employee_id INTEGER NOT NULL,
        title TEXT NOT NULL, description TEXT NOT NULL, created_at TEXT NOT NULL, due_at TEXT NOT NULL,
        status INTEGER NOT NULL DEFAULT 0, started_at TEXT, completed_at TEXT);
    """);
var app = builder.Build();
const string select = "SELECT id,department_id,employee_id,title,description,created_at,due_at,status,started_at,completed_at FROM tasks ";
app.MapGet("/health", () => new { service = "tasks" });
app.MapGet("/tasks", (int? departmentId, int? employeeId) => data.Query(select + """
    WHERE ($department IS NULL OR department_id=$department) AND ($employee IS NULL OR employee_id=$employee) ORDER BY id
    """, Map, ("$department", departmentId), ("$employee", employeeId)));
app.MapGet("/tasks/{id:int}", (int id) => Find(id) is { } task ? Results.Ok(task) : Results.NotFound());
app.MapPost("/tasks", (TaskInput input) =>
{
    var now = DateTimeOffset.UtcNow;
    if (input.DepartmentId <= 0 || input.EmployeeId <= 0 || !ApiData.Details(input.Title, input.Description) || input.DueAt <= now)
        return Results.BadRequest("Проверьте отдел, исполнителя, описание и срок.");
    var id = data.Scalar<long>("""
        INSERT INTO tasks(department_id,employee_id,title,description,created_at,due_at)
        VALUES($department,$employee,$title,$description,$created,$due) RETURNING id
        """, ("$department", input.DepartmentId), ("$employee", input.EmployeeId), ("$title", input.Title.Trim()),
        ("$description", input.Description.Trim()), ("$created", Stamp(now)), ("$due", Stamp(input.DueAt)));
    return Results.Created($"/tasks/{id}", Find((int)id));
});
app.MapPut("/tasks/{id:int}", (int id, TaskEdit edit) =>
{
    if (!ApiData.Details(edit.Title, edit.Description) || edit.DueAt <= DateTimeOffset.UtcNow)
        return Results.BadRequest("Проверьте название, описание и срок.");
    return data.Execute("UPDATE tasks SET title=$title,description=$description,due_at=$due WHERE id=$id AND status=0",
        ("$title", edit.Title.Trim()), ("$description", edit.Description.Trim()), ("$due", Stamp(edit.DueAt)), ("$id", id)) == 1
        ? Results.NoContent() : MissingOrConflict(id);
});
app.MapDelete("/tasks/{id:int}", (int id) => data.Execute("DELETE FROM tasks WHERE id=$id AND status=0", ("$id", id)) == 1
    ? Results.NoContent() : MissingOrConflict(id));
app.MapPost("/tasks/{id:int}/{step}", (int id, string step, int employeeId) =>
{
    if (step is not ("start" or "complete") || Find(id) is not { } old || old.EmployeeId != employeeId)
        return Results.NotFound();
    try
    {
        var now = DateTimeOffset.UtcNow;
        var updated = step == "start" ? TaskRules.Start(old, now) : TaskRules.Complete(old, now);
        var count = data.Execute("""
            UPDATE tasks SET status=$next,started_at=$started,completed_at=$completed WHERE id=$id AND status=$prior
            """, ("$next", (int)updated.Status), ("$started", StampOrNull(updated.StartedAt)),
            ("$completed", StampOrNull(updated.CompletedAt)), ("$id", id), ("$prior", (int)old.Status));
        return count == 1 ? Results.Ok(updated) : Results.Conflict("Задача изменилась.");
    }
    catch (InvalidOperationException e) { return Results.Conflict(e.Message); }
});
app.Run();

TaskItem? Find(int id) => data.Query(select + "WHERE id=$id", Map, ("$id", id)).SingleOrDefault();
IResult MissingOrConflict(int id) => Find(id) is null ? Results.NotFound() : Results.Conflict("Изменить можно только назначенную задачу.");
static string Stamp(DateTimeOffset date) => date.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
static string? StampOrNull(DateTimeOffset? date) => date.HasValue ? Stamp(date.Value) : null;
static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
static TaskItem Map(SqliteDataReader r) => new(r.GetInt32(0), r.GetInt32(1), 0, r.GetInt32(2), r.GetString(3), r.GetString(4),
    At(r.GetString(5)), At(r.GetString(6)), (State)r.GetInt32(7),
    r.IsDBNull(8) ? null : At(r.GetString(8)), r.IsDBNull(9) ? null : At(r.GetString(9)));
