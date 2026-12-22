namespace AutoFipe.Core.Fipe;

public class FipeOptions
{
    public const string Section = "Fipe";
    public const string TokenEnvVar = "AUTOFIPE_FIPE_TOKEN";

    /// <summary>API pública da FIPE (https://deividfortuna.github.io/fipe/v2/).</summary>
    public string BaseUrl { get; set; } = "https://fipe.parallelum.com.br/api/v2/";

    /// <summary>Token opcional (X-Subscription-Token). Sem token o limite é de 500 requisições/dia.</summary>
    public string? Token { get; set; }

    public int TimeoutSeconds { get; set; } = 30;
}
