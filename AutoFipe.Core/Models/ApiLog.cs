namespace AutoFipe.Core.Models;

/// <summary>Registro de uma chamada HTTP à API FIPE (requisição e resposta), para diagnóstico.</summary>
public class ApiLog
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    /// <summary>Início da requisição (UTC).</summary>
    public DateTime DataHora { get; set; } = DateTime.UtcNow;
    /// <summary>Quem fez a chamada: "App" ou "Worker".</summary>
    public string Origem { get; set; } = "";
    public string Metodo { get; set; } = "GET";
    public string Url { get; set; } = "";
    /// <summary>Headers enviados, um por linha ("Nome: valor"); segredos mascarados.</summary>
    public string RequestHeaders { get; set; } = "";
    public string? RequestBody { get; set; }
    /// <summary>Status HTTP; nulo quando não houve resposta (erro de rede, tempo esgotado…).</summary>
    public int? StatusCode { get; set; }
    public string? ResponseHeaders { get; set; }
    public string? ResponseBody { get; set; }
    public long DuracaoMs { get; set; }
    /// <summary>Erro sem resposta HTTP (rede, DNS, tempo esgotado, cancelamento).</summary>
    public string? Erro { get; set; }

    public bool Sucesso => StatusCode is >= 200 and < 300;
}
