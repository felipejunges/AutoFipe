using AutoFipe.Core.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AutoFipe.Core.Services;

public record ResultadoImportacao(int Veiculos, int Cotacoes, int Consultas);

/// <summary>Exporta e importa o banco de dados (arquivo SQLite).</summary>
public class BackupService(AutoFipeDbFactory dbFactory)
{
    /// <summary>Gera uma cópia consistente do banco (VACUUM INTO), mesmo com o Worker em execução.</summary>
    public async Task ExportarAsync(string destino, CancellationToken ct = default)
    {
        destino = Path.GetFullPath(destino);
        if (string.Equals(destino, Path.GetFullPath(dbFactory.DatabasePath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("O destino não pode ser o próprio banco da aplicação.");
        if (File.Exists(destino)) File.Delete(destino);

        await using var db = dbFactory.CreateDbContext();
        await db.Database.OpenConnectionAsync(ct);
        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = "VACUUM INTO $destino;";
        cmd.Parameters.Add(new SqliteParameter("$destino", destino));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Substitui todos os dados atuais pelos do arquivo informado. O arquivo é copiado para uma pasta
    /// temporária e atualizado para o esquema atual antes da cópia; tudo ocorre numa única transação.
    /// </summary>
    public async Task<ResultadoImportacao> ImportarAsync(string origem, CancellationToken ct = default)
    {
        if (!File.Exists(origem))
            throw new FileNotFoundException("Arquivo não encontrado.", origem);

        var temp = Path.Combine(Path.GetTempPath(), $"autofipe-import-{Guid.NewGuid():N}.db");
        File.Copy(origem, temp);
        try
        {
            await ValidarAsync(temp, ct);

            List<Models.Veiculo> veiculos;
            List<Models.Cotacao> cotacoes;
            List<Models.ConsultaLog> consultas;
            await using (var src = AutoFipeDbFactory.Create(temp, pooling: false))
            {
                await src.Database.MigrateAsync(ct);
                veiculos = await src.Veiculos.AsNoTracking().ToListAsync(ct);
                cotacoes = await src.Cotacoes.AsNoTracking().ToListAsync(ct);
                consultas = await src.Consultas.AsNoTracking().ToListAsync(ct);
            }

            await using var db = dbFactory.CreateDbContext();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Consultas.ExecuteDeleteAsync(ct);
            await db.Cotacoes.ExecuteDeleteAsync(ct);
            await db.Veiculos.ExecuteDeleteAsync(ct);
            db.Veiculos.AddRange(veiculos);
            db.Cotacoes.AddRange(cotacoes);
            db.Consultas.AddRange(consultas);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return new ResultadoImportacao(veiculos.Count, cotacoes.Count, consultas.Count);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var f in new[] { temp, temp + "-wal", temp + "-shm" })
                try { File.Delete(f); } catch (IOException) { }
        }
    }

    private static async Task ValidarAsync(string path, CancellationToken ct)
    {
        try
        {
            await using var conn = new SqliteConnection(AutoFipeDbFactory.BuildConnectionString(path, pooling: false));
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('Veiculos','__EFMigrationsHistory');";
            var n = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            if (n < 2) throw new InvalidOperationException("O arquivo não é um banco de dados do AutoFipe.");
        }
        catch (SqliteException ex)
        {
            throw new InvalidOperationException("O arquivo não é um banco SQLite válido.", ex);
        }
    }
}
