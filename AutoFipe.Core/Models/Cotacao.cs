namespace AutoFipe.Core.Models;

public enum OrigemCotacao
{
    /// <summary>Valor da Tabela FIPE obtido pela API.</summary>
    Fipe = 1,
    /// <summary>Outro valor informado pelo usuário (proposta, avaliação etc.), com data completa.</summary>
    Manual = 2,
    /// <summary>Valor da Tabela FIPE de um mês, informado pelo usuário.</summary>
    FipeInformada = 3
}

public static class OrigemCotacaoExtensions
{
    /// <summary>Valor da Tabela FIPE (da API ou informado pelo usuário): um por mês, faz parte da série FIPE.</summary>
    public static bool EhFipe(this OrigemCotacao origem) => origem is OrigemCotacao.Fipe or OrigemCotacao.FipeInformada;
}

public class Cotacao
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid VeiculoId { get; set; }
    public Veiculo? Veiculo { get; set; }

    /// <summary>Data de referência da cotação (para a FIPE, o 1º dia do mês de referência).</summary>
    public DateOnly Data { get; set; }
    public decimal Valor { get; set; }
    public OrigemCotacao Origem { get; set; }
    public string? Observacao { get; set; }
    /// <summary>
    /// Última alteração do <see cref="Valor"/> (UTC); nulo se o valor nunca mudou. Mantido pelo
    /// AutoFipeDbContext ao salvar: só muda quando o valor muda.
    /// </summary>
    public DateTime? ModificadoEm { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}
