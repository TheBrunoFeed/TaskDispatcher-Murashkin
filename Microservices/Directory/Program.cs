using Dispatcher.Microservices;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
var path = Path.GetFullPath(builder.Configuration["db"] ?? "data/lab3-directory.db");
Directory.CreateDirectory(Path.GetDirectoryName(path)!);
var data = new ServiceDb(path);
data.Execute("""
    CREATE TABLE IF NOT EXISTS departments (
        id INTEGER PRIMARY KEY AUTOINCREMENT, company TEXT NOT NULL, name TEXT NOT NULL,
        UNIQUE(company, name));
    """);
var app = builder.Build();
app.MapGet("/health", () => new { service = "directory" });
app.MapGet("/departments", () => data.Query("SELECT id,company,name FROM departments ORDER BY id", Map));
app.MapGet("/departments/{id:int}", (int id) =>
{
    var department = data.Query("SELECT id,company,name FROM departments WHERE id=$id", Map, ("$id", id)).SingleOrDefault();
    return department is null ? Results.NotFound() : Results.Ok(department);
});
app.MapPost("/departments", (DepartmentInput input) =>
{
    if (!Valid(input)) return Results.BadRequest("Укажите компанию и отдел.");
    try
    {
        var id = data.Scalar<long>("INSERT INTO departments(company,name) VALUES($company,$name) RETURNING id",
            ("$company", input.Company.Trim()), ("$name", input.Name.Trim()));
        return Results.Created($"/departments/{id}", new DepartmentRow((int)id, input.Company.Trim(), input.Name.Trim()));
    }
    catch (SqliteException e) when (e.SqliteErrorCode == 19) { return Results.Conflict("Отдел уже есть."); }
});
app.MapPut("/departments/{id:int}", (int id, DepartmentInput input) =>
{
    if (!Valid(input)) return Results.BadRequest("Укажите компанию и отдел.");
    try
    {
        var changed = data.Execute("UPDATE departments SET company=$company,name=$name WHERE id=$id",
            ("$id", id), ("$company", input.Company.Trim()), ("$name", input.Name.Trim()));
        return changed == 1 ? Results.NoContent() : Results.NotFound();
    }
    catch (SqliteException e) when (e.SqliteErrorCode == 19) { return Results.Conflict("Отдел уже есть."); }
});
app.MapDelete("/departments/{id:int}", (int id) => data.Execute("DELETE FROM departments WHERE id=$id", ("$id", id)) == 1
    ? Results.NoContent() : Results.NotFound());
app.Run();

static bool Valid(DepartmentInput data) => ApiData.Text(data.Company, 100) && ApiData.Text(data.Name, 100);
static DepartmentRow Map(SqliteDataReader r) => new(r.GetInt32(0), r.GetString(1), r.GetString(2));
