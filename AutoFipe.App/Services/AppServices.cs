using AutoFipe.Core.Data;
using AutoFipe.Core.Fipe;
using AutoFipe.Core.Services;

namespace AutoFipe.App.Services;

/// <summary>Serviços compartilhados pelos ViewModels.</summary>
public class AppServices(AutoFipeDbFactory db, FipeClient fipe, ConsultaFipeService consulta, BackupService backup, IFileService files)
{
    public AutoFipeDbFactory Db { get; } = db;
    public ExcelExportService Excel { get; } = new(db);
    public ApiLogService ApiLog { get; } = new(db);
    public FipeClient Fipe { get; } = fipe;
    public ConsultaFipeService Consulta { get; } = consulta;
    public BackupService Backup { get; } = backup;
    public IFileService Files { get; } = files;

    public static AppServices Create(IFileService files)
    {
        var db = new AutoFipeDbFactory(AutoFipePaths.ResolveDatabasePath());
        // Toda chamada à API feita pelo App vai para o log da API.
        var fipe = FipeClient.CreateComLog(db, "App");
        return new AppServices(db, fipe, new ConsultaFipeService(db, fipe), new BackupService(db), files);
    }
}
