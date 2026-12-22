using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using AutoFipe.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AutoFipe.App.ViewModels;

/// <summary>Log das últimas consultas à FIPE, de todos os veículos.</summary>
public partial class LogConsultasViewModel(AppServices services) : ViewModelBase
{
    public ObservableCollection<LogItem> Itens { get; } = [];

    [ObservableProperty] private bool _somenteFalhas;
    [ObservableProperty] private string _resumo = "";

    partial void OnSomenteFalhasChanged(bool value) => _ = CarregarAsync();

    [RelayCommand]
    public async Task CarregarAsync()
    {
        await using var db = services.Db.CreateDbContext();
        var query = db.Consultas.AsNoTracking().Include(l => l.Veiculo).AsQueryable();
        if (SomenteFalhas) query = query.Where(l => !l.Sucesso);
        var logs = await query.OrderByDescending(l => l.DataHora).Take(200).ToListAsync();

        Itens.Clear();
        foreach (var l in logs)
            Itens.Add(new LogItem(l, l.Veiculo is null ? "(veículo excluído)" : $"{l.Veiculo.Descricao} · {l.Veiculo.Placa}"));

        Resumo = logs.Count == 0
            ? "Nenhuma consulta registrada."
            : $"Exibindo as {logs.Count} consultas mais recentes ({logs.Count(l => l.Sucesso)} com sucesso).";
    }
}
