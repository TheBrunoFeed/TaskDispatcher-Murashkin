# Корпоративный диспетчер задач

Вариант 36 по дисциплине «Технологии программирования».

## Структура решения

- `Web` — ASP.NET Core, интерфейс, роли и SQLite.
- `Core` и `Core.Tests` — бизнес-правила и тесты NUnit.
- `Microservices` и `Lab4` — проекты лабораторных работ.

## Запуск приложения

Нужен .NET 8 SDK. Из папки с `TaskDispatcher.sln` выполните:

```powershell
dotnet restore TaskDispatcher.sln
dotnet build TaskDispatcher.sln --no-restore
dotnet run --project Web -- --urls http://127.0.0.1:5180 --demo true
```

Откройте `http://127.0.0.1:5180`. Демонстрационные учётные записи:

| Роль | Логин | Пароль |
| --- | --- | --- |
| Администратор | `admin` | `Admin36!demo` |
| Сотрудник технического отдела | `ivanov` | `Employee36!demo` |
| Второй сотрудник технического отдела | `petrova` | `Employee36!demo` |
| Сотрудник отдела снабжения | `smirnov` | `Employee36!demo` |

Учебный режим создаёт записи один раз в новой базе. По умолчанию используется `data/dispatcher.db` относительно рабочей папки приложения. Можно передать `--db <путь>` для отдельной базы. Сохранённые задачи остаются в SQLite после перезапуска, после которого требуется повторный вход. Прототип рассчитан на локальную демонстрацию с вымышленными данными.

Администратор заполняет или редактирует справочники, назначает задачу сотруднику выбранного отдела и проверяет сводку. Сотрудник открывает «Мои задачи» и использует «Начать» и «Завершить». Срок задаётся по Москве. В базе время хранится в UTC. Незавершённая задача просрочена строго после срока.

## Лабораторная работа № 3

В трёх терминалах из папки решения:

```powershell
dotnet run --project Microservices/Directory -- --urls http://127.0.0.1:5181
dotnet run --project Microservices/Tasks -- --urls http://127.0.0.1:5182
dotnet run --project Microservices/Summary -- --urls http://127.0.0.1:5183
```

Первые два процесса хранят данные в своих SQLite-файлах. Для пустых баз создайте отдел, затем задачу и запросите сводку:

```powershell
$department = Invoke-RestMethod -Method Post `
    -Uri http://127.0.0.1:5181/departments -ContentType 'application/json; charset=utf-8' `
    -Body (@{company='Северная служба';name='Технический отдел'} | ConvertTo-Json)
$task = Invoke-RestMethod -Method Post `
    -Uri http://127.0.0.1:5182/tasks -ContentType 'application/json; charset=utf-8' `
    -Body (@{departmentId=$department.id;employeeId=2;title='Сверить список';description='Проверить позиции';dueAt=[DateTimeOffset]::UtcNow.AddDays(2).ToString('o')} | ConvertTo-Json)
Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5182/tasks/$($task.id)/start?employeeId=2"
Invoke-RestMethod -Uri "http://127.0.0.1:5183/summary/$($department.id)"
```

## Лабораторные работы № 4 и № 5

```powershell
dotnet run --project Lab4 -- ./data/dispatcher.log
dotnet test Core.Tests/Core.Tests.csproj
```

Lab4 вызывает библиотеку `Core.dll` и выводит журнал log4net в консоль и файл. `Core.Tests` содержит проверки NUnit.

