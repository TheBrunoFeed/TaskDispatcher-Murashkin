using System.Globalization;
using System.Net;
using System.Text;
using Dispatcher;
using Microsoft.AspNetCore.Antiforgery;
using State = Dispatcher.TaskStatus;

namespace Dispatcher.Web;

public sealed record Assignment(int DepartmentId, int EmployeeId, string Title, string Description, string Due);

internal static class Pages
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    private static string E(string? text) => WebUtility.HtmlEncode(text ?? "");
    private static string Date(DateTimeOffset date) => date.ToOffset(AppStore.MoscowOffset).ToString("dd.MM.yyyy HH:mm", Russian);
    internal static string InputDate(DateTimeOffset date) => date.ToOffset(AppStore.MoscowOffset).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    private static string Token(HttpContext ctx)
    {
        var token = ctx.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(ctx);
        return $"<input type='hidden' name='{E(token.FormFieldName)}' value='{E(token.RequestToken)}'>";
    }

    private static string Alert(string? message, bool ok = false) => string.IsNullOrEmpty(message) ? ""
        : $"<p class='{(ok ? "notice" : "error")}' role='{(ok ? "status" : "alert")}'>{E(message)}</p>";

    private static string Link(string href, string caption, string active) =>
        $"<a href='{href}'{(active == href ? " aria-current='page'" : "")}>{caption}</a>";

    private static IResult Document(HttpContext ctx, string title, string active, string content, int code = 200)
    {
        var user = ctx.User;
        var nav = "";
        if (user.Identity?.IsAuthenticated == true)
        {
            var items = user.IsInRole("Admin")
                ? Link("/summary", "Сводка", active) + Link("/catalog", "Справочники", active) + Link("/assign", "Поставить задачу", active)
                : Link("/my-tasks", "Мои задачи", active);
            nav = $"""
                <nav aria-label="Разделы">{items}</nav>
                <form action="/logout" method="post" class="account">{Token(ctx)}
                <span>{E(user.Identity.Name)}</span><button class="plain" type="submit">Выйти</button></form>
                """;
        }
        return Results.Content($"""
            <!doctype html>
            <html lang="ru"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{E(title)} — Корпоративный диспетчер задач</title><link rel="stylesheet" href="/styles.css"></head>
            <body><a class="skip" href="#content">К содержанию</a><header><div class="shell top">
            <a class="name" href="/">Корпоративный диспетчер задач</a>{nav}</div></header>
            <main id="content" class="shell"><h1>{E(title)}</h1>{content}</main></body></html>
            """, "text/html; charset=utf-8", Encoding.UTF8, code);
    }

    public static IResult Error(HttpContext ctx, string info, int status) =>
        Document(ctx, "Действие недоступно", "", $"{Alert(info)}<p><a href='/'>Вернуться на начальную страницу</a></p>", status);

    public static IResult Login(HttpContext ctx, string? error = null, string login = "") =>
        Document(ctx, "Вход в систему", "", $"""
            {Alert(error)}
            <form method="post" action="/login" class="fields narrow">{Token(ctx)}
            <label>Логин<input name="login" autocomplete="username" maxlength="80" value="{E(login)}" required></label>
            <label>Пароль<input type="password" name="password" autocomplete="current-password" maxlength="160" required></label>
            <div><button type="submit">Войти</button></div></form>
            """);

    public static IResult Summary(HttpContext ctx, AppStore store, int? id)
    {
        var departments = store.Departments();
        var selected = departments.FirstOrDefault(d => d.Id == id) ?? departments.FirstOrDefault();
        if (selected is null) return Document(ctx, "Сводка по задачам отдела", "/summary",
            "<p>Для формирования сводки <a href='/catalog'>добавьте отдел</a>.</p>");
        var now = DateTimeOffset.UtcNow;
        var rows = store.Tasks(department: selected.Id);
        var totals = TaskRules.Summarize(selected.Id, rows.Select(row => row.Item), now);
        var message = ctx.Request.Query.ContainsKey("assigned") ? "Задача назначена." : null;
        return Document(ctx, "Сводка по задачам отдела", "/summary", $"""
            {Alert(message, true)}
            <form method="get" action="/summary" class="filter">
            <label>Отдел<select name="departmentId">{Departments(departments, selected.Id)}</select></label>
            <button type="submit">Показать</button></form>
            <p class="muted">По состоянию на {Date(now)} (МСК)</p>
            <div class="table-scroll"><table class="totals"><caption class="sr-only">Показатели отдела</caption>
            <thead><tr><th scope="col">Всего</th><th scope="col">Назначено</th><th scope="col">В работе</th>
            <th scope="col">Завершено</th><th scope="col">Просрочено сейчас</th><th scope="col">Завершено с опозданием</th></tr></thead>
            <tbody><tr><td>{totals.Total}</td><td>{totals.Assigned}</td><td>{totals.InProgress}</td>
            <td>{totals.Completed}</td><td>{totals.Overdue}</td><td>{totals.CompletedLate}</td></tr></tbody></table></div>
            <h2>Задачи отдела</h2>{TaskTable(ctx, rows, now, false)}
            """);
    }

    public static IResult Catalog(HttpContext ctx, AppStore store, int? companyId = null, int? departmentId = null, string? note = null)
    {
        var companies = store.Companies();
        var departments = store.Departments();
        var company = companies.FirstOrDefault(x => x.Id == companyId);
        var department = departments.FirstOrDefault(x => x.Id == departmentId);
        var saved = ctx.Request.Query.ContainsKey("saved") ? "Запись сохранена." : null;
        var companyRows = string.Concat(companies.Select(x =>
            $"<tr><td>{E(x.Name)}</td><td><a href='/catalog?companyId={x.Id}#company'>Изменить</a></td></tr>"));
        var departmentRows = string.Concat(departments.Select(x =>
            $"<tr><td>{E(x.Name)}</td><td>{E(x.CompanyName)}</td><td><a href='/catalog?departmentId={x.Id}#department'>Изменить</a></td></tr>"));
        var companyOptions = string.Concat(companies.Select(x => Option(x.Id, x.Name, department?.CompanyId == x.Id)));
        return Document(ctx, "Справочники", "/catalog", $"""
            {Alert(note)}{Alert(saved, true)}
            <section id="company"><h2>Компании</h2>{DirectoryTable("Компания", companyRows)}
            <form method="post" action="/catalog/company" class="filter">{Token(ctx)}
            <input type="hidden" name="id" value="{company?.Id ?? 0}">
            <label>Название компании<input name="name" maxlength="100" value="{E(company?.Name)}" required></label>
            <button type="submit">{(company is null ? "Добавить компанию" : "Сохранить компанию")}</button>
            {(company is null ? "" : "<a href='/catalog#company'>Отмена</a>")}</form></section>
            <section id="department"><h2>Отделы</h2>{DirectoryTable("Отдел</th><th scope='col'>Компания", departmentRows)}
            <form method="post" action="/catalog/department" class="filter">{Token(ctx)}
            <input type="hidden" name="id" value="{department?.Id ?? 0}">
            <label>Компания<select name="companyId" required><option value="">Выберите компанию</option>{companyOptions}</select></label>
            <label>Название отдела<input name="name" maxlength="100" value="{E(department?.Name)}" required></label>
            <button type="submit">{(department is null ? "Добавить отдел" : "Сохранить отдел")}</button>
            {(department is null ? "" : "<a href='/catalog#department'>Отмена</a>")}</form></section>
            """);
    }

    private static string DirectoryTable(string columns, string rows) => string.IsNullOrEmpty(rows) ? "<p>Список пока пуст.</p>"
        : $"<div class='table-scroll'><table><thead><tr><th scope='col'>{columns}</th><th scope='col'>Действие</th></tr></thead><tbody>{rows}</tbody></table></div>";

    public static IResult Assign(HttpContext ctx, AppStore store, Assignment request, string? error = null)
    {
        var departments = store.Departments();
        var employees = store.Employees();
        var options = string.Concat(employees.GroupBy(x => x.DepartmentId).Select(group =>
            $"<optgroup label='{E(departments.FirstOrDefault(x => x.Id == group.Key)?.Name)}'>"
            + string.Concat(group.Select(x => Option(x.Id, x.Name, request.EmployeeId == x.Id))) + "</optgroup>"));
        if (employees.Count == 0) return Document(ctx, "Поставить задачу", "/assign", "<p>В справочнике пока нет сотрудников.</p>");
        return Document(ctx, "Поставить задачу", "/assign", $"""
            {Alert(error)}
            <form method="post" action="/assign" class="fields">{Token(ctx)}
            <label>Название<input name="title" maxlength="120" value="{E(request.Title)}" required></label>
            <label>Описание<textarea name="description" maxlength="2000" rows="3" required>{E(request.Description)}</textarea></label>
            <label>Отдел<select name="departmentId" required><option value="">Выберите отдел</option>{Departments(departments, request.DepartmentId)}</select></label>
            <label>Исполнитель<select name="employeeId" required><option value="">Выберите сотрудника</option>{options}</select></label>
            <label>Срок исполнения (МСК)<input type="datetime-local" name="due" value="{E(request.Due)}" required></label>
            <div><button type="submit">Назначить</button> <a class="cancel" href="/summary">Отмена</a></div></form>
            """);
    }

    public static IResult MyTasks(HttpContext ctx, IReadOnlyList<TaskView> rows, string? error = null, int code = 200)
    {
        var message = ctx.Request.Query.ContainsKey("changed") ? "Статус задачи обновлён." : null;
        return Document(ctx, "Мои задачи", "/my-tasks", Alert(error) + Alert(message, true)
            + TaskTable(ctx, rows, DateTimeOffset.UtcNow, true), code);
    }

    private static string TaskTable(HttpContext ctx, IReadOnlyList<TaskView> rows, DateTimeOffset now, bool employee)
    {
        if (rows.Count == 0) return "<p>Задач пока нет.</p>";
        var token = employee ? Token(ctx) : "";
        var html = new StringBuilder("<div class='table-scroll'><table class='tasks'><thead><tr><th scope='col'>Задача</th>");
        if (!employee) html.Append("<th scope='col'>Исполнитель</th>");
        html.Append("<th scope='col'>Срок (МСК)</th><th scope='col'>Статус</th>");
        if (employee) html.Append("<th scope='col'>Действие</th>");
        html.Append("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            var task = row.Item;
            var label = task.Status switch { State.Assigned => "Назначена", State.InProgress => "В работе", _ => "Завершена" };
            var note = TaskRules.IsOverdue(task, now) ? "Просрочена" : TaskRules.IsCompletedLate(task) ? "С опозданием" : "";
            var marks = (task.StartedAt is { } start ? $"<span class='muted'>Начало {Date(start)}</span>" : "")
                + (task.CompletedAt is { } end ? $"<span class='muted'>Завершение {Date(end)}</span>" : "");
            html.Append($"<tr><td><strong>{E(task.Title)}</strong><span class='description'>{E(task.Description)}</span></td>");
            if (!employee) html.Append($"<td>{E(row.Employee)}</td>");
            html.Append($"<td class='deadline'>{Date(task.DueAt)}</td><td>{label}{marks}");
            if (note.Length > 0) html.Append($"<strong class='late'>{note}</strong>");
            html.Append("</td>");
            if (employee)
            {
                var action = task.Status switch
                {
                    State.Assigned => Button(task.Id, "start", "Начать", token, task.Title),
                    State.InProgress => Button(task.Id, "complete", "Завершить", token, task.Title),
                    _ => "—"
                };
                html.Append($"<td>{action}</td>");
            }
            html.Append("</tr>");
        }
        return html.Append("</tbody></table></div>").ToString();
    }

    private static string Button(int id, string command, string title, string token, string taskTitle) =>
        $"<form method='post' action='/my-tasks/{id}/{command}'>{token}<button class='secondary' type='submit' aria-label='{title}: {E(taskTitle)}'>{title}</button></form>";

    private static string Option(int id, string name, bool chosen) => $"<option value='{id}'{(chosen ? " selected" : "")}>{E(name)}</option>";
    private static string Departments(IEnumerable<Department> values, int id) => string.Concat(values.GroupBy(x => x.CompanyName)
        .Select(group => $"<optgroup label='{E(group.Key)}'>"
            + string.Concat(group.Select(d => Option(d.Id, d.Name, d.Id == id))) + "</optgroup>"));
}
