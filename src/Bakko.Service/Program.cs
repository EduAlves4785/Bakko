using Bakko.Core;
using Bakko.Core.Backup;
using Bakko.Core.Data;
using Bakko.Service;

BakkoLog.Source = "service";

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options => options.ServiceName = "Bakko");
builder.Services.AddSingleton(_ => new BakkoDatabase());
builder.Services.AddSingleton<BackupEngine>();
builder.Services.AddHostedService<SchedulerWorker>();

builder.Build().Run();
