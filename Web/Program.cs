using System.Globalization;
using System.Security.Claims;
using Dispatcher.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
var path = Path.GetFullPath(builder.Configuration["db"] ?? "data/dispatcher.db");
Directory.CreateDirectory(Path.GetDirectoryName(path)!);
var store = new AppStore(path);
store.Initialize(builder.Configuration.GetValue<bool>("demo"), DateTimeOffset.UtcNow);
builder.Services.AddSingleton(store);
builder.Services.AddAntiforgery();
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/denied";
    options.Cookie.Name = "Dispatcher.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromHours(4);
});
builder.Services.AddAuthorization();
var app = builder.Build();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    if (HttpMethods.IsPost(context.Request.Method))
    {
        try { await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException)
        {
            await Pages.Error(context, "Форма устарела. Откройте страницу заново.", 400).ExecuteAsync(context);
            return;
        }
    }
    await next(context);
});

app.MapGet("/", (HttpContext ctx) => Results.Redirect(Landing(ctx))).RequireAuthorization();
app.MapGet("/login", (HttpContext ctx) => ctx.User.Identity?.IsAuthenticated == true
    ? Results.Redirect(Landing(ctx)) : Pages.Login(ctx));
app.MapPost("/login", async (HttpContext ctx) =>
{
    var f = await ctx.Request.ReadFormAsync();
    var login = f["login"].ToString().Trim();
    var password = f["password"].ToString();
    var account = login.Length is >= 1 and <= 80 && password.Length is >= 1 and <= 160
        ? store.VerifyLogin(login, password) : null;
    if (account is null) return Pages.Login(ctx, "Проверьте логин и пароль.", login);
    var identity = new ClaimsIdentity(new[]
    {
        new Claim(ClaimTypes.NameIdentifier, account.Id.ToString(CultureInfo.InvariantCulture)),
        new Claim(ClaimTypes.Name, account.Name), new Claim(ClaimTypes.Role, account.Role)
    }, CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Redirect(account.Role == "Admin" ? "/summary" : "/my-tasks");
});
app.MapPost("/logout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).RequireAuthorization();
app.MapGet("/denied", (HttpContext ctx) => Pages.Error(ctx, "У вашей роли нет доступа к этой странице.", 403));

var admin = app.MapGroup("").RequireAuthorization(policy => policy.RequireRole("Admin"));
admin.MapGet("/summary", (HttpContext ctx, int? departmentId) => Pages.Summary(ctx, store, departmentId));
admin.MapGet("/catalog", (HttpContext ctx, int? companyId, int? departmentId) =>
    Pages.Catalog(ctx, store, companyId, departmentId));
admin.MapPost("/catalog/company", async (HttpContext ctx) =>
{
    var f = await ctx.Request.ReadFormAsync();
    var name = f["name"].ToString().Trim();
    var id = FormId(f, "id");
    if (name.Length is < 1 or > 100) return Pages.Catalog(ctx, store, id, note: "Введите название до 100 символов.");
    try
    {
        if (!store.SaveCompany(id, name)) return Pages.Catalog(ctx, store, note: "Компания не найдена.");
        return Results.Redirect("/catalog?saved=1");
    }
    catch (SqliteException e) when (e.SqliteErrorCode == 19)
    {
        return Pages.Catalog(ctx, store, id, note: "Компания с таким названием уже есть.");
    }
});
admin.MapPost("/catalog/department", async (HttpContext ctx) =>
{
    var f = await ctx.Request.ReadFormAsync();
    var name = f["name"].ToString().Trim();
    var id = FormId(f, "id");
    var company = FormId(f, "companyId");
    if (name.Length is < 1 or > 100 || company <= 0)
        return Pages.Catalog(ctx, store, departmentId: id, note: "Выберите компанию и введите название до 100 символов.");
    try
    {
        if (!store.SaveDepartment(id, company, name)) return Pages.Catalog(ctx, store, note: "Отдел не найден.");
        return Results.Redirect("/catalog?saved=1");
    }
    catch (SqliteException e) when (e.SqliteErrorCode == 19)
    {
        return Pages.Catalog(ctx, store, departmentId: id, note: "Проверьте компанию и уникальность названия отдела.");
    }
});
admin.MapGet("/assign", (HttpContext ctx, int? departmentId) =>
    Pages.Assign(ctx, store, new Assignment(departmentId ?? 0, 0, "", "", Pages.InputDate(DateTimeOffset.UtcNow.AddDays(1)))));
admin.MapPost("/assign", async (HttpContext ctx) =>
{
    var f = await ctx.Request.ReadFormAsync();
    var request = new Assignment(FormId(f, "departmentId"), FormId(f, "employeeId"),
        f["title"].ToString().Trim(), f["description"].ToString().Trim(), f["due"].ToString());
    var now = DateTimeOffset.UtcNow;
    if (request.Title.Length is < 1 or > 120 || request.Description.Length is < 1 or > 2000)
        return Pages.Assign(ctx, store, request, "Укажите название до 120 символов и описание до 2000 символов.");
    if (!DateTime.TryParseExact(request.Due, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var time) || time.Year is < 2000 or > 2100)
        return Pages.Assign(ctx, store, request, "Укажите дату и время срока исполнения по Москве.");
    var due = new DateTimeOffset(time, AppStore.MoscowOffset);
    if (due <= now) return Pages.Assign(ctx, store, request, "Срок должен быть позже текущего времени.");
    if (!store.Assign(request.DepartmentId, request.EmployeeId, UserId(ctx), request.Title, request.Description, now, due))
        return Pages.Assign(ctx, store, request, "Выберите сотрудника указанного отдела.");
    return Results.Redirect($"/summary?departmentId={request.DepartmentId}&assigned=1");
});

var employee = app.MapGroup("").RequireAuthorization(policy => policy.RequireRole("Employee"));
buttonRoutes(employee);
app.Run();

void buttonRoutes(RouteGroupBuilder routes)
{
    routes.MapGet("/my-tasks", (HttpContext ctx) => Pages.MyTasks(ctx, store.Tasks(employee: UserId(ctx))));
    routes.MapPost("/my-tasks/{id:int}/{step}", (HttpContext ctx, int id, string step) =>
    {
        if (step is not ("start" or "complete")) return Results.NotFound();
        var error = store.Transition(id, UserId(ctx), step == "complete", DateTimeOffset.UtcNow);
        return error is null ? Results.Redirect("/my-tasks?changed=1")
            : Pages.MyTasks(ctx, store.Tasks(employee: UserId(ctx)), error, 409);
    });
}

static string Landing(HttpContext context) => context.User.IsInRole("Admin") ? "/summary" : "/my-tasks";
static int FormId(IFormCollection form, string name) => int.TryParse(form[name], out var value) ? value : 0;
static int UserId(HttpContext context) => int.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

