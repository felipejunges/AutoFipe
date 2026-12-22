using System.Threading.Tasks;

namespace AutoFipe.App.ViewModels;

/// <summary>Diálogo exibido como overlay modal na janela principal.</summary>
public abstract class DialogViewModel : ViewModelBase
{
    public abstract string Titulo { get; }
}

public abstract class DialogViewModel<T> : DialogViewModel
{
    private readonly TaskCompletionSource<T?> _tcs = new();
    public Task<T?> Resultado => _tcs.Task;
    protected void Fechar(T? resultado) => _tcs.TrySetResult(resultado);
}

public interface IDialogHost
{
    Task<T?> MostrarAsync<T>(DialogViewModel<T> dialogo);
    Task<bool> ConfirmarAsync(string titulo, string mensagem, string confirmar = "Confirmar", bool perigo = false);
    Task AvisarAsync(string titulo, string mensagem);
    void Status(string mensagem);
}
