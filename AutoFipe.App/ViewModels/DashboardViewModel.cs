using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using AutoFipe.App.Services;
using AutoFipe.App.Visual;
using AutoFipe.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace AutoFipe.App.ViewModels;

/// <summary>Dashboard de um veículo: dados, indicadores, gráfico, cotações e últimas consultas.</summary>
public partial class DashboardViewModel : ViewModelBase
{
    private readonly AppServices _services;
    private readonly IDialogHost _host;
    private readonly Func<Guid?, Task> _aoAlterarVeiculos;

    public DashboardViewModel(Veiculo veiculo, AppServices services, IDialogHost host, Func<Guid?, Task> aoAlterarVeiculos)
    {
        _veiculo = veiculo;
        _services = services;
        _host = host;
        _aoAlterarVeiculos = aoAlterarVeiculos;
        Modos =
        [
            new ModoPeriodoOpcao(ModoPeriodo.Ultimos, "Últimos", EscolherModo),
            new ModoPeriodoOpcao(ModoPeriodo.Ano, "Ano", EscolherModo),
            new ModoPeriodoOpcao(ModoPeriodo.Tudo, "Tudo", EscolherModo),
        ];
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Titulo), nameof(TipoTexto), nameof(TemFipe), nameof(BuscaAutomaticaDesligada), nameof(FipeTexto), nameof(RenavamTexto),
        nameof(Placa), nameof(CorFundo), nameof(CorFrente), nameof(Ano), nameof(Cor), nameof(TemRenavam))]
    private Veiculo _veiculo;

    public Guid Id => Veiculo.Id;
    public string Titulo => Veiculo.Descricao;
    public string TipoTexto => Veiculo.Tipo.ToDisplay();
    public string Placa => CoresVeiculo.FormatarPlaca(Veiculo.Placa);
    public string Ano => Veiculo.Ano.ToString();
    public string Cor => Veiculo.Cor;
    public IBrush CorFundo => CoresVeiculo.Fundo(Veiculo.Cor);
    public IBrush CorFrente => CoresVeiculo.Frente(Veiculo.Cor);
    public bool TemFipe => !string.IsNullOrWhiteSpace(Veiculo.CodigoFipe);
    public bool BuscaAutomaticaDesligada => TemFipe && !Veiculo.BuscaAutomatica;
    public string FipeTexto => !TemFipe ? "Sem código FIPE"
        : Veiculo is { CodigoAnoFipe: { } cod, VersaoFipe: { } nome }
            ? $"FIPE {Veiculo.CodigoFipe} · {new VersaoFipeOpcao(cod, nome).Exibicao}"
            : $"FIPE {Veiculo.CodigoFipe}";
    public bool TemRenavam => !string.IsNullOrWhiteSpace(Veiculo.Renavam);
    public string RenavamTexto => $"RENAVAM {Veiculo.Renavam}";

    [ObservableProperty] private string _resumoGrafico = "";

    public ObservableCollection<CotacaoItem> Cotacoes { get; } = [];
    public ObservableCollection<LogItem> Consultas { get; } = [];
    public ObservableCollection<Indicador> Indicadores { get; } = [];

    [ObservableProperty] private ISeries[] _series = [];

    // ---- Período do gráfico ----------------------------------------------------------------

    /// <summary>Modos do seletor: Últimos (N meses), Ano, Tudo.</summary>
    public IReadOnlyList<ModoPeriodoOpcao> Modos { get; }

    /// <summary>Opções do dropdown ao lado do modo: meses (Últimos) ou anos (Ano).</summary>
    public ObservableCollection<SubPeriodoOpcao> SubOpcoes { get; } = [];

    [ObservableProperty] private SubPeriodoOpcao? _subSelecionada;

    public bool MostrarSubOpcoes => _modo != ModoPeriodo.Tudo;

    // Escolha atual; vale para todos os veículos enquanto o app estiver aberto.
    // Ao abrir o app: últimos 12 meses.
    private static ModoPeriodo _modo = ModoPeriodo.Ultimos;
    private static int _meses = 12;
    private static int? _ano;

    private static readonly int[] OpcoesMeses = [12, 24, 36, 48, 60];

    /// <summary>Ano exibido, quando o modo é Ano.</summary>
    private int? AnoAtivo => _modo == ModoPeriodo.Ano ? _ano : null;

    private bool _montandoPeriodos;

    private void EscolherModo(ModoPeriodoOpcao opcao)
    {
        if (_montandoPeriodos) return;
        foreach (var m in Modos) m.Selecionado = ReferenceEquals(m, opcao);
        if (_modo == opcao.Modo) return;
        _modo = opcao.Modo;
        MontarPeriodos();
        AplicarPeriodo();
    }

    partial void OnSubSelecionadaChanged(SubPeriodoOpcao? value)
    {
        if (_montandoPeriodos || value is null) return;
        if (_modo == ModoPeriodo.Ultimos) _meses = value.Valor;
        else if (_modo == ModoPeriodo.Ano) _ano = value.Valor;
        AplicarPeriodo();
    }

    /// <summary>Marca o modo atual e preenche o dropdown (meses, ou anos do atual até o primeiro com cotação).</summary>
    private void MontarPeriodos()
    {
        var opcoes = new List<SubPeriodoOpcao>();
        if (_modo == ModoPeriodo.Ultimos)
        {
            opcoes.AddRange(OpcoesMeses.Select(m => new SubPeriodoOpcao(m, $"{m} meses")));
        }
        else if (_modo == ModoPeriodo.Ano)
        {
            var ultimo = DateTime.Today.Year;
            var primeiro = ultimo;
            if (_cotacoes.Count > 0)
            {
                primeiro = Math.Min(primeiro, _cotacoes.Min(c => c.Data.Year));
                ultimo = Math.Max(ultimo, _cotacoes.Max(c => c.Data.Year));
            }
            for (var a = ultimo; a >= primeiro; a--) opcoes.Add(new SubPeriodoOpcao(a, a.ToString()));
            // Ano escolhido em outro veículo que não existe neste: o mais recente.
            if (_ano is null || opcoes.All(o => o.Valor != _ano)) _ano = opcoes[0].Valor;
        }

        _montandoPeriodos = true;
        try
        {
            foreach (var m in Modos) m.Selecionado = m.Modo == _modo;
            if (!SubOpcoes.Select(o => o.Valor).SequenceEqual(opcoes.Select(o => o.Valor)))
            {
                SubSelecionada = null;
                SubOpcoes.Clear();
                foreach (var o in opcoes) SubOpcoes.Add(o);
            }
            var atual = _modo == ModoPeriodo.Ultimos ? _meses : _ano;
            SubSelecionada = SubOpcoes.FirstOrDefault(o => o.Valor == atual);
            OnPropertyChanged(nameof(MostrarSubOpcoes));
        }
        finally { _montandoPeriodos = false; }
    }

    /// <summary>
    /// Cotações do período: últimos N meses (o mês da cotação mais recente e os N-1 anteriores),
    /// um ano específico ou todo o histórico.
    /// </summary>
    private List<Cotacao> NoPeriodo(List<Cotacao> cot)
    {
        switch (_modo)
        {
            case ModoPeriodo.Ano:
                return cot.Where(c => c.Data.Year == _ano).ToList();
            case ModoPeriodo.Ultimos when cot.Count > 0:
                var ultima = cot.Max(c => c.Data);
                var inicio = new DateOnly(ultima.Year, ultima.Month, 1).AddMonths(-(_meses - 1));
                return cot.Where(c => c.Data >= inicio).ToList();
            default:
                return cot;
        }
    }

    private void AplicarPeriodo()
    {
        var fipe = _cotacoes.Where(c => c.Origem.EhFipe()).ToList();
        MontarIndicadores(fipe.Count > 0 ? fipe : _cotacoes, fipe.Count > 0);
        MontarGrafico(NoPeriodo(_cotacoes));
    }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarGrafico))]
    private bool _temCotacoes;
    [ObservableProperty] private bool _consultando;

    public SolidColorPaint TooltipFundo { get; } = new(new SKColor(0x1F, 0x23, 0x30, 0xF0));
    public SolidColorPaint TooltipTexto { get; } = new(SKColors.White);

    public Axis[] EixoX { get; } =
    [
        // Os rótulos caem a cada 30 dias, não no dia 1º: arredonda para o mês mais próximo
        // (os pontos FIPE ficam no dia 1º de cada mês).
        new DateTimeAxis(TimeSpan.FromDays(30), d => d.AddDays(15).ToString("MMM/yy"))
        {
            LabelsPaint = new SolidColorPaint(SKColors.Gray),
            SeparatorsPaint = null,
            TextSize = 12
        }
    ];

    public Axis[] EixoY { get; } =
    [
        new Axis
        {
            Labeler = v => v.ToString("C0"),
            LabelsPaint = new SolidColorPaint(SKColors.Gray),
            SeparatorsPaint = new SolidColorPaint(SKColors.Gray.WithAlpha(35)) { PathEffect = new LiveChartsCore.SkiaSharpView.Painting.Effects.DashEffect([4, 4]) },
            TextSize = 12
        }
    ];

    public async Task CarregarAsync()
    {
        await using var db = _services.Db.CreateDbContext();
        var veiculo = await db.Veiculos.AsNoTracking().FirstOrDefaultAsync(v => v.Id == Id);
        if (veiculo is null) return;
        Veiculo = veiculo;

        var cotacoes = await db.Cotacoes.AsNoTracking()
            .Where(c => c.VeiculoId == Id)
            .ToListAsync();
        cotacoes = cotacoes.OrderBy(c => c.Data).ThenBy(c => c.CriadoEm).ToList();

        var logs = await db.Consultas.AsNoTracking()
            .Where(l => l.VeiculoId == Id)
            .OrderByDescending(l => l.DataHora)
            .Take(20)
            .ToListAsync();

        _cotacoes = cotacoes;
        var fipe = cotacoes.Where(c => c.Origem.EhFipe()).ToList();

        Cotacoes.Clear();
        for (var i = cotacoes.Count - 1; i >= 0; i--)
        {
            var c = cotacoes[i];
            Cotacao? baseVar;
            if (c.Origem.EhFipe())
            {
                // Valor FIPE: variação em relação ao mês FIPE anterior.
                var idx = fipe.IndexOf(c);
                baseVar = idx > 0 ? fipe[idx - 1] : null;
            }
            else
            {
                // Outro valor: diferença em relação à FIPE vigente na data.
                baseVar = fipe.LastOrDefault(f => f.Data <= c.Data);
            }
            decimal? variacao = baseVar is { Valor: > 0 } ? c.Valor / baseVar.Valor - 1 : null;
            Cotacoes.Add(new CotacaoItem(c, variacao, !c.Origem.EhFipe() && baseVar is not null));
        }

        Consultas.Clear();
        foreach (var l in logs) Consultas.Add(new LogItem(l, Veiculo.Descricao, MostrarVeiculo: false));

        TemCotacoes = cotacoes.Count > 0;
        MontarPeriodos();
        AplicarPeriodo();
    }

    private List<Cotacao> _cotacoes = [];

    private static string Descrever(Cotacao c) => c.Origem switch
    {
        OrigemCotacao.Fipe => $"FIPE · {c.Data:MMMM/yyyy}",
        OrigemCotacao.FipeInformada => $"FIPE (informado) · {c.Data:MMMM/yyyy}",
        _ => $"Outro valor · {c.Data:dd/MM/yyyy}"
    };

    /// <summary>Indicadores sobre a série FIPE; sem valores FIPE, sobre os outros valores.</summary>
    private void MontarIndicadores(List<Cotacao> cot, bool ehFipe)
    {
        Indicadores.Clear();
        if (cot.Count == 0)
        {
            Indicadores.Add(new Indicador("Valor atual", "—", Icones.Dinheiro, "nenhuma cotação", Destaque: true));
            return;
        }

        var atual = cot[^1];
        Indicadores.Add(new Indicador(ehFipe ? "Valor FIPE atual" : "Valor atual", atual.Valor.ToString("C"),
            Icones.Dinheiro, Descrever(atual), Destaque: true));

        if (cot.Count > 1)
            Indicadores.Add(Variacao("Última variação", cot[^2], atual));

        // A variação longa e o maior valor seguem o período escolhido no gráfico.
        var periodo = NoPeriodo(cot);
        var nomeMax = ehFipe ? "Maior valor FIPE" : "Maior valor";
        const string nomeMaxCurto = "Maior valor"; // com período no título, "FIPE" não cabe no cartão
        switch (_modo)
        {
            case ModoPeriodo.Ano:
                var ano = _ano!.Value;
                if (periodo.Count == 0)
                {
                    Indicadores.Add(new Indicador($"Em {ano}", "—", Icones.Calendario, "sem valores neste ano"));
                    return;
                }
                if (periodo.Count > 1)
                    Indicadores.Add(Variacao($"Em {ano}", periodo[0], periodo[^1]));
                AdicionarMaximo(periodo, $"{nomeMaxCurto} em {ano}");
                return;

            case ModoPeriodo.Ultimos:
                // Variação de N meses: contra o mesmo mês N meses antes (fica fora do gráfico, que mostra
                // só os N meses mais recentes). Sem esse histórico, a variação desde o primeiro valor.
                var filtrado = periodo.Count < cot.Count;
                var baseN = cot.LastOrDefault(c => c.Data <= atual.Data.AddMonths(-_meses));
                if (baseN is not null)
                    Indicadores.Add(Variacao($"Em {_meses} meses", baseN, atual));
                else if (cot.Count > 1)
                    Indicadores.Add(Variacao("Desde o início", cot[0], atual));
                AdicionarMaximo(periodo, filtrado ? $"{nomeMaxCurto} em {_meses} meses" : nomeMax);
                return;

            default:
                if (cot.Count > 1)
                    Indicadores.Add(Variacao("Desde o início", cot[0], atual));
                AdicionarMaximo(cot, nomeMax);
                return;
        }
    }

    private void AdicionarMaximo(List<Cotacao> periodo, string titulo)
    {
        var max = periodo.MaxBy(c => c.Valor)!;
        var min = periodo.MinBy(c => c.Valor)!;
        Indicadores.Add(new Indicador(titulo, max.Valor.ToString("C0"), Icones.Estrela,
            $"{max.Data:MM/yyyy} · mínima {min.Valor:C0}"));
    }

    private static Indicador Variacao(string titulo, Cotacao de, Cotacao para)
    {
        var diff = para.Valor - de.Valor;
        var pct = de.Valor == 0 ? 0 : diff / de.Valor;
        return new Indicador(titulo, pct.ToString("+0.0%;-0.0%;0.0%"),
            diff < 0 ? Icones.Baixa : Icones.Alta,
            $"{diff.ToString("+R$ #,##0;-R$ #,##0;R$ 0")} desde {de.Data:MM/yyyy}",
            diff == 0 ? null : diff > 0);
    }

    /// <summary>Linha: série FIPE (da API e informada). Pontos laranja: outros valores.</summary>
    private void MontarGrafico(List<Cotacao> cot)
    {
        var azul = new SKColor(0x4F, 0x46, 0xE5);
        var laranja = new SKColor(0xF5, 0x9E, 0x0B);

        var fipe = cot.Where(c => c.Origem.EhFipe())
            .Select(c => new DateTimePoint(c.Data.ToDateTime(TimeOnly.MinValue), (double)c.Valor)).ToArray();
        var outros = cot.Where(c => !c.Origem.EhFipe())
            .Select(c => new DateTimePoint(c.Data.ToDateTime(TimeOnly.MinValue), (double)c.Valor)).ToArray();

        var series = new List<ISeries>();
        if (fipe.Length > 0)
            series.Add(new LineSeries<DateTimePoint>
            {
                Name = "FIPE",
                Values = fipe,
                LineSmoothness = 0.35,
                // Pontos discretos; em períodos longos, menores para não embolar.
                GeometrySize = fipe.Length > 36 ? 4 : 6,
                Stroke = new SolidColorPaint(azul, 3),
                GeometryStroke = new SolidColorPaint(azul, 2),
                GeometryFill = new SolidColorPaint(SKColors.White),
                Fill = new LinearGradientPaint(
                    [azul.WithAlpha(90), azul.WithAlpha(5)],
                    new SKPoint(0.5f, 0), new SKPoint(0.5f, 1)),
                YToolTipLabelFormatter = p => $"FIPE {p.Model!.DateTime:MMMM/yyyy}: {p.Model.Value:C}"
            });

        if (outros.Length > 0)
            series.Add(new ScatterSeries<DateTimePoint>
            {
                Name = "Outros valores",
                Values = outros,
                GeometrySize = 10,
                Stroke = new SolidColorPaint(laranja, 1.5f),
                Fill = new SolidColorPaint(laranja.WithAlpha(160)),
                YToolTipLabelFormatter = p => $"Outro valor {p.Model!.DateTime:dd/MM/yyyy}: {p.Model.Value:C}"
            });

        Series = series.ToArray();
        SemCotacoesNoPeriodo = _cotacoes.Count > 0 && cot.Count == 0;
        if (AnoAtivo is { } ano)
        {
            // Ano inteiro no eixo, mesmo com poucos meses preenchidos.
            EixoX[0].MinLimit = new DateTime(ano, 1, 1).AddDays(-12).Ticks;
            EixoX[0].MaxLimit = new DateTime(ano, 12, 1).AddDays(12).Ticks;
        }
        else
        {
            EixoX[0].MinLimit = null;
            EixoX[0].MaxLimit = null;
        }
        TemOutrosValores = outros.Length > 0;

        var partes = new List<string>();
        if (fipe.Length > 0) partes.Add(fipe.Length == 1 ? "1 valor FIPE" : $"{fipe.Length} valores FIPE");
        if (outros.Length > 0) partes.Add(outros.Length == 1 ? "1 outro valor" : $"{outros.Length} outros valores");
        if (cot.Count == 0 && AnoAtivo is { } anoVazio) partes.Add($"Nenhum valor em {anoVazio}");
        else if (cot.Count < _cotacoes.Count) partes.Add($"{_cotacoes.Count - cot.Count} fora do período");
        if (cot.Count > 0) partes.Add(cot[0].Data.ToString("MMM/yyyy") == cot[^1].Data.ToString("MMM/yyyy")
            ? cot[0].Data.ToString("MMM/yyyy")
            : $"{cot[0].Data:MMM/yyyy} a {cot[^1].Data:MMM/yyyy}");
        ResumoGrafico = string.Join(" · ", partes);
    }

    [ObservableProperty] private bool _temOutrosValores;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarGrafico))]
    private bool _semCotacoesNoPeriodo;

    public bool MostrarGrafico => TemCotacoes && !SemCotacoesNoPeriodo;

    /// <summary>Meses que já têm valor FIPE (exceto a cotação em edição), para evitar duplicidade.</summary>
    private Dictionary<DateOnly, decimal> MesesFipe(Guid? exceto = null) =>
        _cotacoes.Where(c => c.Origem.EhFipe() && c.Id != exceto)
            .GroupBy(c => c.Data)
            .ToDictionary(g => g.Key, g => g.First().Valor);

    [RelayCommand]
    private async Task EditarVeiculo()
    {
        await using var db = _services.Db.CreateDbContext();
        var veiculo = await db.Veiculos.FirstOrDefaultAsync(v => v.Id == Id);
        if (veiculo is null) return;
        if (await _host.MostrarAsync(new VeiculoFormViewModel(_services.Fipe, veiculo)) is null) return;
        await db.SaveChangesAsync();
        _host.Status("Veículo atualizado.");
        await _aoAlterarVeiculos(Id);
    }

    [RelayCommand]
    private async Task ExcluirVeiculo()
    {
        if (!await _host.ConfirmarAsync("Excluir veículo",
                $"Excluir {Veiculo.Descricao} ({Veiculo.Placa}) e todas as suas cotações? Esta ação não pode ser desfeita.",
                "Excluir", perigo: true))
            return;

        await using var db = _services.Db.CreateDbContext();
        await db.Veiculos.Where(v => v.Id == Id).ExecuteDeleteAsync();
        _host.Status("Veículo excluído.");
        await _aoAlterarVeiculos(null);
    }

    [RelayCommand]
    private async Task ConsultarFipe()
    {
        if (!TemFipe || Consultando) return;
        Consultando = true;
        try
        {
            var log = await Task.Run(() => _services.Consulta.ConsultarAsync(Id, "App"));
            _host.Status(log.Sucesso ? $"FIPE: {log.Mensagem}" : $"Falha na consulta FIPE: {log.Mensagem}");
            await _aoAlterarVeiculos(Id);
        }
        catch (Exception ex)
        {
            await _host.AvisarAsync("Erro", ex.Message);
        }
        finally
        {
            Consultando = false;
        }
    }

    [RelayCommand]
    private async Task NovaCotacao()
    {
        var cotacao = await _host.MostrarAsync(new CotacaoFormViewModel(Id, MesesFipe()));
        if (cotacao is null) return;
        await using var db = _services.Db.CreateDbContext();
        db.Cotacoes.Add(cotacao);
        await db.SaveChangesAsync();
        _host.Status(cotacao.Origem.EhFipe() ? $"Valor FIPE de {cotacao.Data:MMMM/yyyy} incluído." : "Cotação incluída.");
        await _aoAlterarVeiculos(Id);
    }

    [RelayCommand]
    private async Task EditarCotacao(CotacaoItem? item)
    {
        if (item is null) return;
        await using var db = _services.Db.CreateDbContext();
        var cotacao = await db.Cotacoes.FirstOrDefaultAsync(c => c.Id == item.Cotacao.Id);
        if (cotacao is null) return;
        if (await _host.MostrarAsync(new CotacaoFormViewModel(Id, MesesFipe(cotacao.Id), cotacao)) is null) return;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (InvalidOperationException ex)
        {
            await _host.AvisarAsync("Cotação não alterada", ex.Message);
            return;
        }
        _host.Status("Cotação atualizada.");
        await _aoAlterarVeiculos(Id);
    }

    [RelayCommand]
    private async Task ExcluirCotacao(CotacaoItem? item)
    {
        if (item is null) return;
        if (!await _host.ConfirmarAsync("Excluir cotação",
                $"Excluir a cotação {item.OrigemTexto} de {item.DataTexto} ({item.ValorTexto})?", "Excluir", perigo: true))
            return;
        await using var db = _services.Db.CreateDbContext();
        await db.Cotacoes.Where(c => c.Id == item.Cotacao.Id).ExecuteDeleteAsync();
        _host.Status("Cotação excluída.");
        await _aoAlterarVeiculos(Id);
    }
}
