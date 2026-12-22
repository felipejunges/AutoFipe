using AutoFipe.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace AutoFipe.Core.Data;

public class AutoFipeDbContext(DbContextOptions<AutoFipeDbContext> options) : DbContext(options)
{
    public DbSet<Veiculo> Veiculos => Set<Veiculo>();
    public DbSet<Cotacao> Cotacoes => Set<Cotacao>();
    public DbSet<ConsultaLog> Consultas => Set<ConsultaLog>();
    public DbSet<ApiLog> ApiLogs => Set<ApiLog>();
    public DbSet<Configuracao> Configuracoes => Set<Configuracao>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AplicarRegrasCotacoes();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        AplicarRegrasCotacoes();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    /// <summary>
    /// Regras de cotações já gravadas: o mês (e, para valores FIPE, a data) nunca muda; ModificadoEm
    /// só muda quando o valor muda.
    /// </summary>
    private void AplicarRegrasCotacoes()
    {
        foreach (var e in ChangeTracker.Entries<Cotacao>().Where(e => e.State == EntityState.Modified))
        {
            var dataOriginal = e.Property(c => c.Data).OriginalValue;
            var data = e.Entity.Data;
            var mudouMes = data.Year != dataOriginal.Year || data.Month != dataOriginal.Month;
            var origem = e.Property(c => c.Origem).OriginalValue;
            if (mudouMes || (origem.EhFipe() && data != dataOriginal))
                throw new InvalidOperationException(
                    $"Não é permitido alterar o mês de uma cotação ({dataOriginal:MM/yyyy} → {data:MM/yyyy}).");

            var valor = e.Property(c => c.Valor);
            var modificado = e.Property(c => c.ModificadoEm);
            if (valor.OriginalValue != valor.CurrentValue)
            {
                modificado.CurrentValue = DateTime.UtcNow;
            }
            else
            {
                modificado.CurrentValue = modificado.OriginalValue;
                modificado.IsModified = false;
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Veiculo>(e =>
        {
            e.ToTable("Veiculos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Marca).HasMaxLength(80).IsRequired();
            e.Property(x => x.Modelo).HasMaxLength(150).IsRequired();
            e.Property(x => x.Placa).HasMaxLength(10).IsRequired();
            e.Property(x => x.Cor).HasMaxLength(40).IsRequired();
            e.Property(x => x.Renavam).HasMaxLength(20);
            e.Property(x => x.CodigoFipe).HasMaxLength(20);
            e.Property(x => x.CodigoAnoFipe).HasMaxLength(12);
            e.Property(x => x.VersaoFipe).HasMaxLength(40);
            e.HasIndex(x => x.Placa);
            e.Ignore(x => x.Descricao);
        });

        b.Entity<Cotacao>(e =>
        {
            e.ToTable("Cotacoes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Observacao).HasMaxLength(500);
            e.HasOne(x => x.Veiculo).WithMany(v => v.Cotacoes)
                .HasForeignKey(x => x.VeiculoId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.VeiculoId, x.Data });
        });

        b.Entity<ConsultaLog>(e =>
        {
            e.ToTable("Consultas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Mensagem).HasMaxLength(1000);
            e.Property(x => x.Origem).HasMaxLength(20);
            e.Property(x => x.CodigoFipe).HasMaxLength(20);
            e.Property(x => x.MesReferencia).HasMaxLength(40);
            // Excluir o veículo mantém o histórico de consultas, sem vínculo.
            e.HasOne(x => x.Veiculo).WithMany(v => v.Consultas)
                .HasForeignKey(x => x.VeiculoId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.DataHora);
        });

        b.Entity<ApiLog>(e =>
        {
            e.ToTable("ApiLogs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Origem).HasMaxLength(20);
            e.Property(x => x.Metodo).HasMaxLength(10);
            e.Property(x => x.Url).HasMaxLength(2000);
            e.Property(x => x.Erro).HasMaxLength(2000);
            e.HasIndex(x => x.DataHora);
            e.Ignore(x => x.Sucesso);
        });

        b.Entity<Configuracao>(e =>
        {
            e.ToTable("Configuracoes");
            e.HasKey(x => x.Chave);
            e.Property(x => x.Chave).HasMaxLength(100);
            e.Property(x => x.Valor).HasMaxLength(2000);
        });
    }
}
