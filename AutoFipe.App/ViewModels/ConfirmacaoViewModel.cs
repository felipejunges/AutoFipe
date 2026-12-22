using CommunityToolkit.Mvvm.Input;

namespace AutoFipe.App.ViewModels;

public partial class ConfirmacaoViewModel(string titulo, string mensagem, string textoConfirmar, bool podeCancelar = true,
    bool perigo = false)
    : DialogViewModel<bool>
{
    public override string Titulo { get; } = titulo;
    public string Mensagem { get; } = mensagem;
    public string TextoConfirmar { get; } = textoConfirmar;
    public bool PodeCancelar { get; } = podeCancelar;
    public bool Perigo { get; } = perigo;
    public bool Normal => !Perigo;

    [RelayCommand] private void Confirmar() => Fechar(true);
    [RelayCommand] private void Cancelar() => Fechar(false);
}
