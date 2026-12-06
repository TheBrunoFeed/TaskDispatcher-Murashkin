using System.Text;
using Dispatcher;
using log4net;
using log4net.Config;

Console.OutputEncoding = Encoding.UTF8;
var path = Path.GetFullPath(args.Length > 0 ? args[0] : "dispatcher.log");
Directory.CreateDirectory(Path.GetDirectoryName(path)!);
GlobalContext.Properties["LogPath"] = path;
var repository = LogManager.GetRepository(typeof(Program).Assembly);
XmlConfigurator.Configure(repository, new FileInfo(Path.Combine(AppContext.BaseDirectory, "log4net.config")));
var log = LogManager.GetLogger("Диспетчер");
var created = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(3));
var due = created.AddHours(2);
var item = new TaskItem(36, 10, 1, 2, "Проверить заявки отдела", "", created, due);

try
{
    log.Info($"{nameof(TaskRules.IsOverdue)}: задача {item.Id}, на границе срока: {TaskRules.IsOverdue(item, due)}");
    log.Info($"{nameof(TaskRules.Start)}: задача {item.Id}, зарегистрировано начало");
    var started = TaskRules.Start(item, created.AddMinutes(15));
    log.Info($"{nameof(TaskRules.IsOverdue)}: задача {item.Id}, после срока: {TaskRules.IsOverdue(started, due.AddMinutes(1))}");
    log.Info($"{nameof(TaskRules.Complete)}: задача {item.Id}, зарегистрировано завершение");
    var completed = TaskRules.Complete(started, due.AddMinutes(20));
    log.Info($"{nameof(TaskRules.IsCompletedLate)}: задача {item.Id}, завершена с опозданием: {TaskRules.IsCompletedLate(completed)}");
    var summary = TaskRules.Summarize(10, [completed], due.AddMinutes(20));
    log.Info($"{nameof(TaskRules.Summarize)}: отдел 10, всего {summary.Total}, завершено {summary.Completed}, текущих просрочек {summary.Overdue}, завершено с опозданием {summary.CompletedLate}");
    try { TaskRules.Start(completed, due.AddMinutes(30)); }
    catch (InvalidOperationException e) { log.Warn($"{nameof(TaskRules.Start)}: задача {item.Id}, {e.Message}"); }
}
finally
{
    LogManager.ShutdownRepository();
}
