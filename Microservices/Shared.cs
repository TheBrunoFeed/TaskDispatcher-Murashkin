using Dispatcher;
using State = Dispatcher.TaskStatus;

namespace Dispatcher.Microservices;

public sealed record DepartmentRow(int Id, string Company, string Name);
public sealed record DepartmentInput(string Company, string Name);
public sealed record TaskInput(int DepartmentId, int EmployeeId, string Title, string Description, DateTimeOffset DueAt);
public sealed record TaskEdit(string Title, string Description, DateTimeOffset DueAt);
public sealed record SummaryResponse(DepartmentRow Department, DepartmentSummary Totals);

internal static class ApiData
{
    public static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;
    public static bool Details(string? title, string? description) => Text(title, 120) && Text(description, 2000);
    public static JsonSerializerOptionsBuilder Options => new();
}
internal sealed class JsonSerializerOptionsBuilder
{
    public void Configure(Microsoft.AspNetCore.Http.Json.JsonOptions config) =>
        config.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
}
