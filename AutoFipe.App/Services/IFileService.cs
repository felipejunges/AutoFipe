using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace AutoFipe.App.Services;

public interface IFileService
{
    Task<string?> SalvarBancoAsync(string nomeSugerido);
    Task<string?> AbrirBancoAsync();
    Task<string?> SalvarPlanilhaAsync(string nomeSugerido);
    Task CopiarTextoAsync(string texto);
}

public class FileService(Func<TopLevel?> topLevel) : IFileService
{
    private static readonly FilePickerFileType Sqlite = new("Banco AutoFipe (*.db)")
    {
        Patterns = ["*.db", "*.sqlite", "*.sqlite3"],
        MimeTypes = ["application/vnd.sqlite3", "application/x-sqlite3"]
    };

    private static readonly FilePickerFileType Planilha = new("Planilha Excel (*.xlsx)")
    {
        Patterns = ["*.xlsx"],
        MimeTypes = ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"],
        AppleUniformTypeIdentifiers = ["org.openxmlformats.spreadsheetml.sheet"]
    };

    private IStorageProvider Storage =>
        topLevel()?.StorageProvider ?? throw new InvalidOperationException("Janela não disponível.");

    public async Task<string?> SalvarBancoAsync(string nomeSugerido)
    {
        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar banco de dados",
            SuggestedFileName = nomeSugerido,
            DefaultExtension = "db",
            FileTypeChoices = [Sqlite],
            ShowOverwritePrompt = true
        });
        return file?.TryGetLocalPath();
    }

    public async Task CopiarTextoAsync(string texto)
    {
        if (topLevel()?.Clipboard is { } clipboard) await clipboard.SetTextAsync(texto);
    }

    public async Task<string?> SalvarPlanilhaAsync(string nomeSugerido)
    {
        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar para Excel",
            SuggestedFileName = nomeSugerido,
            DefaultExtension = "xlsx",
            FileTypeChoices = [Planilha],
            ShowOverwritePrompt = true
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> AbrirBancoAsync()
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar banco de dados",
            AllowMultiple = false,
            FileTypeFilter = [Sqlite, FilePickerFileTypes.All]
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
}
