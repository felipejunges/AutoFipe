using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using AutoFipe.App.Services;
using AutoFipe.Core.Models;
using AutoFipe.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutoFipe.App.ViewModels;

/// <summary>Log das chamadas HTTP à API FIPE (App e Worker), com detalhe e retenção configurável.</summary>
public partial class LogApiViewModel(AppServices services, IDialogHost host) : ViewModelBase
{
    private const int Limite = 500;
    private CancellationTokenSource? _filtroCts;

    public ObservableCollection<ApiLogItem> Itens { get; } = [];
    public IReadOnlyList<string> Origens { get; } = ["Todas", "App", "Worker"];

    [ObservableProperty] private ApiLogItem? _selecionado;
    [ObservableProperty] private ApiLogDetalhe? _detalhe;
    [ObservableProperty] private bool _somenteErros;
    [ObservableProperty] private string _texto = "";
    [ObservableProperty] private string _origem = "Todas";
    [ObservableProperty] private string _resumo = "";
    [ObservableProperty] private decimal? _diasRetencao = ApiLogService.DiasRetencaoPadrao;
    [ObservableProperty] private bool _retencaoAlterada;
    [ObservableProperty] private bool _limpezaAutomatica = true;
    private int _diasSalvos = ApiLogService.DiasRetencaoPadrao;
    private bool _carregandoConfig;

    public int DiasMaximo => ApiLogService.DiasRetencaoMaximo;
    public bool TemItens => Itens.Count > 0;

    partial void OnSomenteErrosChanged(bool value) => _ = CarregarAsync();
    partial void OnOrigemChanged(string value) => _ = CarregarAsync();
    partial void OnDiasRetencaoChanged(decimal? value) => RetencaoAlterada = value is { } d && (int)d != _diasSalvos;
    partial void OnLimpezaAutomaticaChanged(bool value)
    {
        if (!_carregandoConfig) _ = SalvarLimpezaAutomaticaAsync(value);
    }

    /// <summary>Busca por texto com pequena espera, para não consultar a cada tecla.</summary>
    partial void OnTextoChanged(string value)
    {
        _filtroCts?.Cancel();
        var cts = _filtroCts = new CancellationTokenSource();
        _ = Task.Delay(350, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled) Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = CarregarAsync());
        }, TaskScheduler.Default);
    }

    partial void OnSelecionadoChanged(ApiLogItem? value) => _ = CarregarDetalheAsync(value);

    public async Task InicializarAsync()
    {
        _diasSalvos = await services.ApiLog.ObterDiasRetencaoAsync();
        _carregandoConfig = true;
        try { LimpezaAutomatica = await services.ApiLog.ObterLimpezaAutomaticaAsync(); }
        finally { _carregandoConfig = false; }
        DiasRetencao = _diasSalvos;
        RetencaoAlterada = false;
        await services.ApiLog.ReciclarSeAutomaticoAsync();
        await CarregarAsync();
    }

    [RelayCommand]
    public async Task CarregarAsync()
    {
        var idSelecionado = Selecionado?.Log.Id;
        var filtro = new FiltroApiLog(SomenteErros, Texto, Origem == "Todas" ? null : Origem, Limite);
        var logs = await services.ApiLog.ListarAsync(filtro);
        var total = await services.ApiLog.ContarAsync();

        Itens.Clear();
        foreach (var l in logs) Itens.Add(new ApiLogItem(l));
        OnPropertyChanged(nameof(TemItens));
        Selecionado = Itens.FirstOrDefault(i => i.Log.Id == idSelecionado) ?? Itens.FirstOrDefault();
        if (Selecionado is null) Detalhe = null;

        var filtrado = SomenteErros || !string.IsNullOrWhiteSpace(Texto) || Origem != "Todas";
        Resumo = total == 0
            ? "Nenhuma chamada registrada." + (LimpezaAutomatica
                ? $" Os registros são mantidos por {_diasSalvos} dia(s)."
                : " A limpeza automática está desligada.")
            : (filtrado ? $"{logs.Count} de {total} registro(s) com os filtros" : $"{total} registro(s)")
              + (logs.Count == Limite ? $" · exibindo os {Limite} mais recentes" : "")
              + (LimpezaAutomatica ? $" · mantidos por {_diasSalvos} dia(s)" : " · limpeza automática desligada");
    }

    private async Task CarregarDetalheAsync(ApiLogItem? item)
    {
        if (item is null) { Detalhe = null; return; }
        var log = await services.ApiLog.ObterAsync(item.Log.Id);
        if (Selecionado != item) return; // seleção mudou enquanto carregava
        Detalhe = log is null ? null : new ApiLogDetalhe(log);
    }

    [RelayCommand]
    private async Task SalvarRetencao()
    {
        if (DiasRetencao is not { } d) return;
        var dias = (int)d;
        var removidos = await services.ApiLog.DefinirDiasRetencaoAsync(dias);
        _diasSalvos = Math.Clamp(dias, 1, ApiLogService.DiasRetencaoMaximo);
        DiasRetencao = _diasSalvos;
        RetencaoAlterada = false;
        host.Status(removidos > 0
            ? $"Retenção do log da API: {_diasSalvos} dia(s). {removidos} registro(s) antigo(s) removido(s)."
            : $"Retenção do log da API: {_diasSalvos} dia(s).");
        await CarregarAsync();
    }

    private async Task SalvarLimpezaAutomaticaAsync(bool ligada)
    {
        await services.ApiLog.DefinirLimpezaAutomaticaAsync(ligada);
        var removidos = ligada ? await services.ApiLog.ReciclarSeAutomaticoAsync() : 0;
        host.Status(!ligada
            ? "Limpeza automática do log da API desligada. Os registros só são removidos manualmente."
            : removidos > 0
                ? $"Limpeza automática ligada: {removidos} registro(s) com mais de {_diasSalvos} dia(s) removido(s)."
                : $"Limpeza automática ligada: registros com mais de {_diasSalvos} dia(s) serão removidos.");
        await CarregarAsync();
    }

    /// <summary>Remove agora os registros mais antigos que o número de dias informado (mesmo com a limpeza automática desligada).</summary>
    [RelayCommand]
    private async Task ReciclarAgora()
    {
        if (DiasRetencao is not { } d) return;
        var dias = Math.Clamp((int)d, 1, ApiLogService.DiasRetencaoMaximo);
        var antigos = await services.ApiLog.ContarAntigosAsync(dias);
        if (antigos == 0)
        {
            host.Status($"Nenhum registro do log da API tem mais de {dias} dia(s). Nada foi excluído.");
            return;
        }
        var alerta = RetencaoAlterada ? $" O prazo de {dias} dia(s) ainda não foi salvo; ele é usado só nesta reciclagem." : "";
        if (!await host.ConfirmarAsync("Reciclar log da API",
                $"{antigos} registro(s) com mais de {dias} dia(s) serão excluídos. Esta ação não pode ser desfeita.{alerta} Continuar?",
                "Reciclar", perigo: true))
            return;
        var n = await services.ApiLog.ReciclarAsync(dias);
        host.Status($"Log da API reciclado: {n} registro(s) com mais de {dias} dia(s) excluído(s).");
        await CarregarAsync();
    }

    [RelayCommand]
    private async Task ExcluirTudo()
    {
        var total = await services.ApiLog.ContarAsync();
        if (total == 0)
        {
            host.Status("O log da API já está vazio.");
            return;
        }
        if (!await host.ConfirmarAsync("Excluir todo o log da API",
                $"Todos os {total} registro(s) de chamadas à API serão excluídos. Esta ação não pode ser desfeita. Continuar?",
                "Excluir tudo", perigo: true))
            return;
        var n = await services.ApiLog.LimparTudoAsync();
        host.Status($"Log da API excluído: {n} registro(s).");
        await CarregarAsync();
    }

    [RelayCommand]
    private async Task Copiar()
    {
        if (Detalhe is null) return;
        await services.Files.CopiarTextoAsync(Detalhe.ComoTexto());
        host.Status("Detalhes da chamada copiados para a área de transferência.");
    }

    [RelayCommand]
    private async Task CopiarCorpo()
    {
        if (Detalhe?.Corpo is not { Length: > 0 } corpo) return;
        await services.Files.CopiarTextoAsync(corpo);
        host.Status("Corpo da resposta copiado para a área de transferência.");
    }
}

/// <summary>Linha da lista de chamadas.</summary>
public record ApiLogItem(ApiLog Log)
{
    public string Hora => Log.DataHora.ToLocalTime().ToString("dd/MM HH:mm:ss");
    public string Status => Log.StatusCode?.ToString() ?? "ERRO";
    public bool Sucesso => Log.Sucesso;
    public bool Falha => !Log.Sucesso;
    public string Caminho => ApiLogDetalhe.CaminhoRelativo(Log.Url);
    public string Duracao => $"{Log.DuracaoMs:N0} ms";
    public string Origem => Log.Origem;
    public string Dica => Log.Erro ?? $"{Log.Metodo} {Log.Url}";
}

public record ParametroItem(string Nome, string Valor);

/// <summary>Detalhe completo de uma chamada.</summary>
public class ApiLogDetalhe
{
    private static readonly JsonSerializerOptions JsonIndentado = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // mantém acentos legíveis
    };

    public ApiLogDetalhe(ApiLog log)
    {
        Log = log;
        Parametros = ExtrairParametros(log.Url);
        Corpo = FormatarCorpo(log.ResponseBody);
    }

    public ApiLog Log { get; }
    public IReadOnlyList<ParametroItem> Parametros { get; }
    public string? Corpo { get; }

    public string Titulo => $"{Log.Metodo} {CaminhoRelativo(Log.Url)}";
    public string Quando => $"{Log.DataHora.ToLocalTime():dd/MM/yyyy HH:mm:ss} · {Log.DuracaoMs:N0} ms · {Log.Origem}";
    public string StatusTexto => Log.StatusCode is { } s
        ? $"{s} {(Enum.IsDefined(typeof(HttpStatusCode), s) ? ((HttpStatusCode)s).ToString() : "")}".Trim()
        : "Sem resposta";
    public bool Sucesso => Log.Sucesso;
    public bool Falha => !Log.Sucesso;
    public bool TemErro => !string.IsNullOrWhiteSpace(Log.Erro);
    public bool TemRespostaHeaders => !string.IsNullOrWhiteSpace(Log.ResponseHeaders);
    public bool TemCorpo => !string.IsNullOrEmpty(Corpo);
    public bool TemCorpoRequisicao => !string.IsNullOrEmpty(Log.RequestBody);
    public string RequestHeaders => string.IsNullOrWhiteSpace(Log.RequestHeaders) ? "(nenhum)" : Log.RequestHeaders;

    /// <summary>"https://…/api/v2/cars/001004-9/years" → "/cars/001004-9/years".</summary>
    public static string CaminhoRelativo(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return url;
        var caminho = uri.AbsolutePath;
        var i = caminho.IndexOf("/api/v2", StringComparison.OrdinalIgnoreCase);
        if (i >= 0) caminho = caminho[(i + 7)..];
        return Uri.UnescapeDataString(caminho) + uri.Query;
    }

    /// <summary>
    /// Parâmetros da requisição: os do caminho REST da FIPE (tipo, código, ano-modelo, recurso)
    /// e os da query string.
    /// </summary>
    private static List<ParametroItem> ExtrairParametros(string url)
    {
        var lista = new List<ParametroItem>();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return lista;

        var seg = CaminhoRelativo(uri.GetLeftPart(UriPartial.Path)).Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (seg.Length > 0)
        {
            lista.Add(new("Tipo", seg[0] switch
            {
                "cars" => "cars (carro)",
                "motorcycles" => "motorcycles (moto)",
                "trucks" => "trucks (caminhão)",
                _ => seg[0]
            }));
            if (seg.Length > 1 && seg[0] is "cars" or "motorcycles" or "trucks")
            {
                if (seg[1] == "brands")
                {
                    if (seg.Length > 2) lista.Add(new("Marca", seg[2]));
                    if (seg.Length > 4) lista.Add(new("Modelo", seg[4]));
                    if (seg.Length > 6) lista.Add(new("Ano-modelo", seg[6]));
                }
                else
                {
                    lista.Add(new("Código FIPE", seg[1]));
                    if (seg.Length > 3 && seg[2] == "years") lista.Add(new("Ano-modelo", seg[3]));
                }
                var recurso = seg[^1];
                if (recurso is "years" or "history" or "brands" or "models")
                    lista.Add(new("Recurso", recurso switch
                    {
                        "years" => "years (anos/versões disponíveis)",
                        "history" => "history (histórico de preços)",
                        _ => recurso
                    }));
                else if (seg.Length > 3 && seg[2] == "years")
                    lista.Add(new("Recurso", "preço atual da versão"));
            }
        }

        var query = HttpUtility.ParseQueryString(uri.Query);
        foreach (var chave in query.AllKeys.Where(k => k is not null))
            lista.Add(new($"?{chave}", query[chave] ?? ""));
        return lista;
    }

    private static string? FormatarCorpo(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo)) return corpo;
        var t = corpo.TrimStart();
        if (t.StartsWith('{') || t.StartsWith('['))
        {
            try
            {
                using var doc = JsonDocument.Parse(corpo);
                return JsonSerializer.Serialize(doc.RootElement, JsonIndentado);
            }
            catch (JsonException) { /* não é JSON válido (ex.: truncado): mostra como veio */ }
        }
        return corpo;
    }

    public string ComoTexto()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{Log.Metodo} {Log.Url}");
        sb.AppendLine($"Data: {Log.DataHora.ToLocalTime():dd/MM/yyyy HH:mm:ss} · Duração: {Log.DuracaoMs} ms · Origem: {Log.Origem}");
        sb.AppendLine($"Status: {StatusTexto}");
        if (TemErro) sb.AppendLine($"Erro: {Log.Erro}");
        sb.AppendLine().AppendLine("Parâmetros:");
        foreach (var p in Parametros) sb.AppendLine($"  {p.Nome}: {p.Valor}");
        sb.AppendLine().AppendLine("Headers da requisição:").AppendLine(RequestHeaders);
        if (TemCorpoRequisicao) sb.AppendLine().AppendLine("Corpo da requisição:").AppendLine(Log.RequestBody);
        if (TemRespostaHeaders) sb.AppendLine().AppendLine("Headers da resposta:").AppendLine(Log.ResponseHeaders);
        if (TemCorpo) sb.AppendLine().AppendLine("Corpo da resposta:").AppendLine(Corpo);
        return sb.ToString();
    }
}
