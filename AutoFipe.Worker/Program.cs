using AutoFipe.Core.Data;
using AutoFipe.Core.Fipe;
using AutoFipe.Core.Services;
using AutoFipe.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Permite rodar como serviço do systemd (Linux) ou serviço do Windows.
builder.Services.AddSystemd();
builder.Services.AddWindowsService(o => o.ServiceName = "AutoFipe Worker");

builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection(WorkerOptions.Section));

var fipeOptions = builder.Configuration.GetSection(FipeOptions.Section).Get<FipeOptions>() ?? new FipeOptions();
builder.Services.AddSingleton(fipeOptions);
var dbPath = AutoFipePaths.ResolveDatabasePath(builder.Configuration["Database:Path"]);
var dbFactory = new AutoFipeDbFactory(dbPath);
builder.Services.AddSingleton(dbFactory);
builder.Services.AddTransient<ConsultaFipeService>();
builder.Services.AddTransient<ApiLogService>();

// Cada chamada à API FIPE é gravada no log da API (tabela ApiLogs), visível no App.
builder.Services.AddHttpClient<FipeClient>()
    .AddHttpMessageHandler(() => new ApiLogHandler(dbFactory, "Worker"));

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
