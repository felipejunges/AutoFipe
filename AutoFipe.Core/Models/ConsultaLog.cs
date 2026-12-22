namespace AutoFipe.Core.Models;

public class ConsultaLog
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid? VeiculoId { get; set; }
    public Veiculo? Veiculo { get; set; }

    public DateTime DataHora { get; set; } = DateTime.UtcNow;
    public bool Sucesso { get; set; }
    public string? CodigoFipe { get; set; }
    public string? MesReferencia { get; set; }
    public decimal? Valor { get; set; }
    public string Mensagem { get; set; } = "";
    /// <summary>Quem disparou a consulta: "Worker" ou "App".</summary>
    public string Origem { get; set; } = "";
}
