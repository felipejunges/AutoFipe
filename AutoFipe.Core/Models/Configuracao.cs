namespace AutoFipe.Core.Models;

/// <summary>Configuração compartilhada entre App e Worker (chave/valor, no banco).</summary>
public class Configuracao
{
    public string Chave { get; set; } = "";
    public string Valor { get; set; } = "";
}
