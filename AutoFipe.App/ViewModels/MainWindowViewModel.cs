using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using AutoFipe.App.Services;
using AutoFipe.Core.Models;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AutoFipe.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IDialogHost
{
    private readonly AppServices _services;
    private readonly DispatcherTimer _autoRefresh;
    private bool _carregando;

    public MainWindowViewModel(AppServices services)
    {
        _services = services;
        CaminhoBanco = services.Db.DatabasePath;
        CarregarTema();

        // O Worker grava no mesmo banco em segundo plano: recarrega periodicamente.
        _autoRefresh = new DispatcherTimer(TimeSpan.FromMinutes(2), DispatcherPriority.Background,
            async (_, _) => { if (Dialogo is null) await AtualizarAsync(); });
        _autoRefresh.Start();
    }

    public string CaminhoBanco { get; }
    public ObservableCollection<VeiculoItem> Veiculos { get; } = [];

    [ObservableProperty] private VeiculoItem? _veiculoSelecionado;
    [ObservableProperty] private ViewModelBase? _conteudo;
    [ObservableProperty] private DialogViewModel? _dialogo;
    [ObservableProperty] private string? _mensagemStatus;
    [ObservableProperty] private string _filtro = "";
    [ObservableProperty] private bool _ocupado;

    public bool SemVeiculos => Veiculos.Count == 0;

    partial void OnFiltroChanged(string value) => _ = CarregarVeiculosAsync(VeiculoSelecionado?.Id);

    partial void OnVeiculoSelecionadoChanged(VeiculoItem? value)
    {
        if (_carregando) return;
        if (value is null)
        {
            if (Conteudo is DashboardViewModel) Conteudo = null;
            return;
        }
        _ = AbrirDashboardAsync(value.Veiculo);
    }

    public async Task InicializarAsync()
    {
        try
        {
            await CarregarVeiculosAsync(null);
            if (Veiculos.Count > 0) VeiculoSelecionado = Veiculos[0];
            _ = Task.Run(async () =>
            {
                try { await _services.ApiLog.ReciclarSeAutomaticoAsync(); } catch { /* não essencial */ }
            });
        }
        catch (Exception ex)
        {
            await AvisarAsync("Erro ao abrir o banco", ex.Message);
        }
    }

    private async Task AbrirDashboardAsync(Veiculo veiculo)
    {
        var dash = new DashboardViewModel(veiculo, _services, this, AoAlterarVeiculosAsync);
        Conteudo = dash;
        await dash.CarregarAsync();
    }

    private async Task CarregarVeiculosAsync(Guid? selecionar)
    {
        await using var db = _services.Db.CreateDbContext();
        var veiculos = await db.Veiculos.AsNoTracking().ToListAsync();
        // Valor exibido na lista: o FIPE mais recente; sem FIPE, o último outro valor.
        var ultimas = (await db.Cotacoes.AsNoTracking()
                .Select(c => new { c.VeiculoId, c.Data, c.Valor, c.CriadoEm, c.Origem })
                .ToListAsync())
            .GroupBy(c => c.VeiculoId)
            .ToDictionary(g => g.Key, g => g
                .OrderBy(c => c.Origem.EhFipe() ? 1 : 0).ThenBy(c => c.Data).ThenBy(c => c.CriadoEm).Last());

        var termo = Filtro.Trim();
        var itens = veiculos
            .Where(v => termo.Length == 0
                        || v.Descricao.Contains(termo, StringComparison.OrdinalIgnoreCase)
                        || v.Placa.Contains(termo.Replace("-", ""), StringComparison.OrdinalIgnoreCase))
            .OrderBy(v => v.Marca).ThenBy(v => v.Modelo).ThenBy(v => v.Placa)
            .Select(v => ultimas.TryGetValue(v.Id, out var u)
                ? new VeiculoItem(v, u.Valor, u.Data)
                : new VeiculoItem(v, null, null))
            .ToList();

        _carregando = true;
        try
        {
            Veiculos.Clear();
            foreach (var i in itens) Veiculos.Add(i);
            VeiculoSelecionado = selecionar is null ? null : Veiculos.FirstOrDefault(v => v.Id == selecionar);
        }
        finally
        {
            _carregando = false;
        }
        OnPropertyChanged(nameof(SemVeiculos));
    }

    /// <summary>Chamado pelo dashboard quando algo muda: recarrega a lista e o veículo atual.</summary>
    private async Task AoAlterarVeiculosAsync(Guid? veiculoId)
    {
        await CarregarVeiculosAsync(veiculoId);
        if (VeiculoSelecionado is { } sel)
        {
            if (Conteudo is DashboardViewModel d && d.Id == sel.Id) await d.CarregarAsync();
            else await AbrirDashboardAsync(sel.Veiculo);
        }
        else if (Conteudo is DashboardViewModel)
        {
            Conteudo = null;
        }
    }

    [RelayCommand]
    private async Task AtualizarAsync()
    {
        try
        {
            await CarregarVeiculosAsync(VeiculoSelecionado?.Id ?? (Conteudo as DashboardViewModel)?.Id);
            switch (Conteudo)
            {
                case DashboardViewModel d when VeiculoSelecionado?.Id == d.Id: await d.CarregarAsync(); break;
                case DashboardViewModel: Conteudo = null; break;
                case LogConsultasViewModel l: await l.CarregarAsync(); break;
                case LogApiViewModel a: await a.CarregarAsync(); break;
            }
        }
        catch (Exception ex)
        {
            Status($"Erro ao atualizar: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task NovoVeiculo()
    {
        var veiculo = await MostrarAsync(new VeiculoFormViewModel(_services.Fipe));
        if (veiculo is null) return;
        await using (var db = _services.Db.CreateDbContext())
        {
            db.Veiculos.Add(veiculo);
            await db.SaveChangesAsync();
        }
        Status($"Veículo {veiculo.Descricao} cadastrado.");
        await AoAlterarVeiculosAsync(veiculo.Id);

        if (!string.IsNullOrWhiteSpace(veiculo.CodigoFipe) && Conteudo is DashboardViewModel d
            && await ConfirmarAsync("Consultar FIPE", "Deseja buscar agora a cotação FIPE deste veículo?", "Consultar"))
            await d.ConsultarFipeCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private async Task AbrirLog()
    {
        VeiculoSelecionado = null;
        var log = new LogConsultasViewModel(_services);
        Conteudo = log;
        await log.CarregarAsync();
    }

    [RelayCommand]
    private async Task AbrirLogApi()
    {
        VeiculoSelecionado = null;
        var log = new LogApiViewModel(_services, this);
        Conteudo = log;
        await log.InicializarAsync();
    }

    [RelayCommand]
    private async Task Exportar()
    {
        try
        {
            var destino = await _services.Files.SalvarBancoAsync($"autofipe-{DateTime.Now:yyyyMMdd-HHmm}.db");
            if (destino is null) return;
            Ocupado = true;
            await Task.Run(() => _services.Backup.ExportarAsync(destino));
            Status($"Banco exportado para {destino}");
        }
        catch (Exception ex)
        {
            await AvisarAsync("Erro ao exportar", ex.Message);
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    private async Task ExportarExcel()
    {
        try
        {
            if (Veiculos.Count == 0)
            {
                await AvisarAsync("Exportar para Excel", "Não há veículos cadastrados para exportar.");
                return;
            }
            var destino = await _services.Files.SalvarPlanilhaAsync($"autofipe-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
            if (destino is null) return;
            if (!destino.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) destino += ".xlsx";
            Ocupado = true;
            var n = await Task.Run(() => _services.Excel.ExportarAsync(destino));
            Status($"Planilha exportada ({n} veículo(s), uma aba cada) para {destino}");
        }
        catch (System.IO.IOException ex)
        {
            await AvisarAsync("Erro ao exportar", $"Não foi possível gravar a planilha. Ela está aberta em outro programa?\n\n{ex.Message}");
        }
        catch (Exception ex)
        {
            await AvisarAsync("Erro ao exportar", ex.Message);
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    private async Task Importar()
    {
        try
        {
            var origem = await _services.Files.AbrirBancoAsync();
            if (origem is null) return;
            if (!await ConfirmarAsync("Importar banco de dados",
                    "Todos os veículos, cotações e consultas atuais serão SUBSTITUÍDOS pelos do arquivo selecionado. " +
                    "Considere exportar um backup antes. Continuar?", "Importar", perigo: true))
                return;

            Ocupado = true;
            var r = await Task.Run(() => _services.Backup.ImportarAsync(origem));
            Conteudo = null;
            await CarregarVeiculosAsync(null);
            if (Veiculos.Count > 0) VeiculoSelecionado = Veiculos[0];
            Status($"Importação concluída: {r.Veiculos} veículo(s), {r.Cotacoes} cotação(ões), {r.Consultas} consulta(s).");
        }
        catch (Exception ex)
        {
            await AvisarAsync("Erro ao importar", ex.Message);
        }
        finally
        {
            Ocupado = false;
        }
    }

    [ObservableProperty] private string _temaTexto = "Tema: sistema";

    // Preferência de tema guardada ao lado do banco padrão (não vai junto na exportação).
    private static readonly string ArquivoTema = System.IO.Path.Combine(
        System.IO.Path.GetDirectoryName(AutoFipe.Core.Data.AutoFipePaths.DefaultDatabasePath)!, "tema.txt");

    private void AplicarTema(string tema)
    {
        if (Application.Current is not { } app) return;
        (app.RequestedThemeVariant, TemaTexto) = tema switch
        {
            "claro" => (ThemeVariant.Light, "Tema: claro"),
            "escuro" => (ThemeVariant.Dark, "Tema: escuro"),
            _ => (ThemeVariant.Default, "Tema: sistema")
        };
    }

    private void CarregarTema()
    {
        try { if (System.IO.File.Exists(ArquivoTema)) AplicarTema(System.IO.File.ReadAllText(ArquivoTema).Trim()); }
        catch (System.IO.IOException) { }
    }

    [RelayCommand]
    private void AlternarTema()
    {
        var proximo = TemaTexto switch { "Tema: sistema" => "claro", "Tema: claro" => "escuro", _ => "sistema" };
        AplicarTema(proximo);
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ArquivoTema)!);
            System.IO.File.WriteAllText(ArquivoTema, proximo);
        }
        catch (System.IO.IOException) { }
    }

    // ---- IDialogHost ----

    public async Task<T?> MostrarAsync<T>(DialogViewModel<T> dialogo)
    {
        Dialogo = dialogo;
        try { return await dialogo.Resultado; }
        finally { Dialogo = null; }
    }

    public Task<bool> ConfirmarAsync(string titulo, string mensagem, string confirmar = "Confirmar", bool perigo = false) =>
        MostrarAsync(new ConfirmacaoViewModel(titulo, mensagem, confirmar, perigo: perigo));

    public Task AvisarAsync(string titulo, string mensagem) =>
        MostrarAsync(new ConfirmacaoViewModel(titulo, mensagem, "OK", podeCancelar: false));

    public void Status(string mensagem) => MensagemStatus = $"{DateTime.Now:HH:mm} · {mensagem}";
}
