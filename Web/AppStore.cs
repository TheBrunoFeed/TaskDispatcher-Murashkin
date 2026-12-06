using System.Globalization;
using Dispatcher;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using State = Dispatcher.TaskStatus;

namespace Dispatcher.Web;

public sealed record Account(int Id, string Login, string Name, string Role, int? DepartmentId, string Hash);
public sealed record Company(int Id, string Name);
public sealed record Department(int Id, int CompanyId, string CompanyName, string Name);
public sealed record TaskView(TaskItem Item, string Employee, string Company, string Department);

public sealed class AppStore(string path)
{
    public static readonly TimeSpan MoscowOffset = TimeSpan.FromHours(3);
    private readonly string connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = path, ForeignKeys = true, DefaultTimeout = 5
    }.ToString();
    private static readonly PasswordHasher<string> Passwords = new();

    public void Initialize(bool demo, DateTimeOffset now)
    {
        using var db = Open();
        using var schema = Command(db, """
            CREATE TABLE IF NOT EXISTS companies (
                id INTEGER PRIMARY KEY, name TEXT NOT NULL COLLATE NAME_NOCASE UNIQUE);
            CREATE TABLE IF NOT EXISTS departments (
                id INTEGER PRIMARY KEY, company_id INTEGER NOT NULL REFERENCES companies(id),
                name TEXT NOT NULL COLLATE NAME_NOCASE, UNIQUE(company_id, name));
            CREATE TABLE IF NOT EXISTS users (
                id INTEGER PRIMARY KEY, login TEXT NOT NULL COLLATE NAME_NOCASE UNIQUE,
                full_name TEXT NOT NULL, password_hash TEXT NOT NULL,
                role TEXT NOT NULL CHECK(role IN ('Admin','Employee')),
                department_id INTEGER REFERENCES departments(id),
                CHECK((role = 'Admin' AND department_id IS NULL) OR
                      (role = 'Employee' AND department_id IS NOT NULL)));
            CREATE TABLE IF NOT EXISTS tasks (
                id INTEGER PRIMARY KEY, department_id INTEGER NOT NULL REFERENCES departments(id),
                author_id INTEGER NOT NULL REFERENCES users(id),
                employee_id INTEGER NOT NULL REFERENCES users(id),
                title TEXT NOT NULL, description TEXT NOT NULL, created_at TEXT NOT NULL,
                due_at TEXT NOT NULL CHECK(due_at > created_at),
                status INTEGER NOT NULL CHECK(status IN (0,1,2)),
                started_at TEXT, completed_at TEXT,
                CHECK((status = 0 AND started_at IS NULL AND completed_at IS NULL) OR
                      (status = 1 AND started_at IS NOT NULL AND completed_at IS NULL) OR
                      (status = 2 AND started_at IS NOT NULL AND completed_at IS NOT NULL)),
                CHECK(started_at IS NULL OR started_at >= created_at),
                CHECK(completed_at IS NULL OR completed_at >= started_at));
            CREATE INDEX IF NOT EXISTS tasks_department ON tasks(department_id);
            CREATE INDEX IF NOT EXISTS tasks_employee ON tasks(employee_id);
            """);
        schema.ExecuteNonQuery();
        if (!demo) return;

        using var transaction = db.BeginTransaction();
        using var count = Command(db, "SELECT count(*) FROM users");
        count.Transaction = transaction;
        if ((long)count.ExecuteScalar()! > 0) return;

        using var seed = Command(db, """
            INSERT INTO companies VALUES (1,'Северная служба'),(2,'Городские системы');
            INSERT INTO departments VALUES
                (1,1,'Технический отдел'),(2,1,'Отдел снабжения'),(3,2,'Проектный отдел');
            INSERT INTO users(id,login,full_name,role,department_id,password_hash) VALUES
                (1,'admin','Ольга Соколова','Admin',NULL,$admin),
                (2,'ivanov','Андрей Иванов','Employee',1,$ivanov),
                (3,'petrova','Елена Петрова','Employee',1,$petrova),
                (4,'smirnov','Павел Смирнов','Employee',2,$smirnov);
            INSERT INTO tasks VALUES
                (1,1,1,2,'Сверить список оборудования','Проверить позиции по ведомости за ноябрь и отметить расхождения.', $created,$due1,0,NULL,NULL),
                (2,1,1,2,'Подготовить сводку по заявкам','Собрать открытые заявки отдела в одну таблицу.', $created,$due2,1,$started,NULL),
                (3,1,1,3,'Проверить доступ к архиву','Уточнить права сотрудников на чтение общего архива.', $created,$due3,0,NULL,NULL),
                (4,1,1,2,'Обновить график обслуживания','Уточнить даты с ответственными за оборудование.', $created,$due4,2,$started,$completed),
                (5,1,1,3,'Собрать перечень рабочих станций','Сверить инвентарные номера.', $created,$due5,2,$started,$completed),
                (6,2,1,4,'Запросить цены на комплектующие','Собрать предложения поставщиков.', $created,$due1,0,NULL,NULL);
            """,
            ("$admin", Passwords.HashPassword("admin", "Admin36!demo")),
            ("$ivanov", Passwords.HashPassword("ivanov", "Employee36!demo")),
            ("$petrova", Passwords.HashPassword("petrova", "Employee36!demo")),
            ("$smirnov", Passwords.HashPassword("smirnov", "Employee36!demo")),
            ("$created", Stamp(now.AddDays(-4))), ("$started", Stamp(now.AddDays(-3))),
            ("$completed", Stamp(now.AddDays(-1))), ("$due1", Stamp(now.AddDays(2))),
            ("$due2", Stamp(now.AddDays(-1))), ("$due3", Stamp(now.AddDays(3))),
            ("$due4", Stamp(now.AddDays(-2))), ("$due5", Stamp(now)));
        seed.Transaction = transaction;
        seed.ExecuteNonQuery();
        transaction.Commit();
    }

    public Account? VerifyLogin(string login, string password)
    {
        var account = Read("""
            SELECT id, login, full_name, role, department_id, password_hash FROM users WHERE login = $login
            """, ReadAccount, ("$login", login)).SingleOrDefault();
        return account is not null && Passwords.VerifyHashedPassword(account.Login, account.Hash, password)
            != PasswordVerificationResult.Failed ? account : null;
    }

    public IReadOnlyList<Company> Companies() => Read("SELECT id, name FROM companies ORDER BY name",
        r => new Company(r.GetInt32(0), r.GetString(1)));

    public IReadOnlyList<Department> Departments() => Read("""
        SELECT d.id, c.id, c.name, d.name FROM departments d JOIN companies c ON c.id = d.company_id
        ORDER BY c.name, d.name
        """, r => new Department(r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.GetString(3)));

    public IReadOnlyList<Account> Employees() => Read("""
        SELECT id, login, full_name, role, department_id, '' FROM users WHERE role = 'Employee' ORDER BY full_name
        """, ReadAccount);

    public bool SaveCompany(int id, string name) => (id == 0
        ? Execute("INSERT INTO companies(name) VALUES($name)", ("$name", name))
        : Execute("UPDATE companies SET name=$name WHERE id=$id", ("$name", name), ("$id", id))) == 1;

    public bool SaveDepartment(int id, int company, string name) => (id == 0
        ? Execute("INSERT INTO departments(company_id,name) VALUES($company,$name)",
            ("$company", company), ("$name", name))
        : Execute("UPDATE departments SET company_id=$company,name=$name WHERE id=$id",
            ("$company", company), ("$name", name), ("$id", id))) == 1;

    public bool Assign(int department, int employee, int author, string title, string description,
        DateTimeOffset created, DateTimeOffset due) => Execute("""
        INSERT INTO tasks(department_id, author_id, employee_id, title, description, created_at, due_at, status)
        SELECT $department, $author, $employee, $title, $description, $created, $due, 0
        WHERE EXISTS(SELECT 1 FROM users WHERE id=$employee AND department_id=$department AND role='Employee')
          AND EXISTS(SELECT 1 FROM users WHERE id=$author AND role='Admin')
        """, ("$department", department), ("$author", author), ("$employee", employee), ("$title", title),
        ("$description", description), ("$created", Stamp(created)), ("$due", Stamp(due))) == 1;

    public IReadOnlyList<TaskView> Tasks(int? department = null, int? employee = null) => Read("""
        SELECT t.id, t.department_id, t.author_id, t.employee_id, t.title, t.description,
               t.created_at, t.due_at, t.status, t.started_at, t.completed_at, u.full_name, c.name, d.name
        FROM tasks t JOIN users u ON u.id=t.employee_id
        JOIN departments d ON d.id=t.department_id JOIN companies c ON c.id=d.company_id
        WHERE ($department IS NULL OR t.department_id=$department) AND ($employee IS NULL OR t.employee_id=$employee)
        ORDER BY t.status, t.due_at, t.id
        """, r => new TaskView(ReadTask(r), r.GetString(11), r.GetString(12), r.GetString(13)),
        ("$department", department), ("$employee", employee));

    public string? Transition(int id, int employee, bool completing, DateTimeOffset now)
    {
        var task = Read("""
            SELECT id,department_id,author_id,employee_id,title,description,created_at,due_at,status,started_at,completed_at
            FROM tasks WHERE id=$id AND employee_id=$employee
            """, ReadTask, ("$id", id), ("$employee", employee)).SingleOrDefault();
        if (task is null) return "Задача недоступна.";
        TaskItem updated;
        try { updated = completing ? TaskRules.Complete(task, now) : TaskRules.Start(task, now); }
        catch (InvalidOperationException exception) { return exception.Message; }
        var updatedCount = Execute("""
            UPDATE tasks SET status=$next,started_at=$started,completed_at=$completed
            WHERE id=$id AND employee_id=$employee AND status=$previous
            """, ("$next", (int)updated.Status), ("$started", StampOrNull(updated.StartedAt)),
            ("$completed", StampOrNull(updated.CompletedAt)), ("$id", id), ("$employee", employee),
            ("$previous", (int)task.Status));
        return updatedCount == 1 ? null : "Статус изменился. Обновите список задач.";
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        db.CreateCollation("NAME_NOCASE", (a, b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase));
        return db;
    }

    private static SqliteCommand Command(SqliteConnection db, string sql, params (string Name, object? Value)[] values)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        foreach (var value in values) command.Parameters.AddWithValue(value.Name, value.Value ?? DBNull.Value);
        return command;
    }

    private int Execute(string sql, params (string, object?)[] values)
    {
        using var db = Open();
        using var cmd = Command(db, sql, values);
        return cmd.ExecuteNonQuery();
    }

    private List<T> Read<T>(string sql, Func<SqliteDataReader, T> map, params (string, object?)[] values)
    {
        using var db = Open();
        using var cmd = Command(db, sql, values);
        using var reader = cmd.ExecuteReader();
        var result = new List<T>();
        while (reader.Read()) result.Add(map(reader));
        return result;
    }

    private static Account ReadAccount(SqliteDataReader r) => new(r.GetInt32(0), r.GetString(1), r.GetString(2),
        r.GetString(3), r.IsDBNull(4) ? null : r.GetInt32(4), r.GetString(5));

    private static TaskItem ReadTask(SqliteDataReader r) => new(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2),
        r.GetInt32(3), r.GetString(4), r.GetString(5), Parse(r.GetString(6)), Parse(r.GetString(7)),
        (State)r.GetInt32(8), r.IsDBNull(9) ? null : Parse(r.GetString(9)), r.IsDBNull(10) ? null : Parse(r.GetString(10)));

    private static string Stamp(DateTimeOffset date) => date.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
    private static string? StampOrNull(DateTimeOffset? date) => date is { } time ? Stamp(time) : null;
    private static DateTimeOffset Parse(string date) => DateTimeOffset.Parse(date, CultureInfo.InvariantCulture);
}

