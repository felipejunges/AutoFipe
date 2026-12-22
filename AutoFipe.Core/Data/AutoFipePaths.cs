namespace AutoFipe.Core.Data;

public static class AutoFipePaths
{
    /// <summary>Variável de ambiente que permite sobrescrever o caminho do banco.</summary>
    public const string DatabasePathEnvVar = "AUTOFIPE_DB";

    /// <summary>
    /// Caminho padrão do banco SQLite, compartilhado entre o App e o Worker:
    /// %LOCALAPPDATA%/AutoFipe/autofipe.db (Windows) ou ~/.local/share/AutoFipe/autofipe.db (Linux).
    /// </summary>
    public static string DefaultDatabasePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create), "AutoFipe", "autofipe.db");

    public static string ResolveDatabasePath(string? configured = null)
    {
        var path = Environment.GetEnvironmentVariable(DatabasePathEnvVar);
        if (string.IsNullOrWhiteSpace(path)) path = configured;
        if (string.IsNullOrWhiteSpace(path)) path = DefaultDatabasePath;
        path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }
}
