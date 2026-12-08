using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using SaSkinManager.Core;
using SaSkinManager.Core.Swap;

namespace SaSkinManager.App.ViewModels;

/// <summary>Apagar a biblioteca inteira de skins.</summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// Antes de apagar, desfaz as trocas e tira as skins adicionadas, para o jogo não ficar com
    /// arquivos que o programa não consegue mais mostrar.
    /// </summary>
    [RelayCommand]
    private void ResetLibrary()
    {
        int skins = _library.Skins.Count;
        if (skins == 0)
        {
            Toasts.Show(L.T("A biblioteca já está vazia.", "The library is already empty."), ToastKind.Info);
            return;
        }
        int swaps = _swaps.Manifest.Records.Count;
        int added = Added.Records.Count;

        var text = L.T($"Apagar todas as {skins} skins da biblioteca?", $"Delete all {skins} skins from the library?");
        if (swaps > 0)
            text += L.T($"\n\n• {swaps} troca(s) ativa(s) serão desfeitas (os personagens voltam ao original).",
                        $"\n\n• {swaps} active swap(s) will be undone (the characters go back to the original).");
        if (added > 0)
            text += L.T($"\n• {added} skin(s) adicionada(s) serão removidas do jogo.",
                        $"\n• {added} added skin(s) will be removed from the game.");
        if (Profiles.Profiles.Count > 0)
            text += L.T($"\n• {Profiles.Profiles.Count} perfil(is) de trocas serão apagados.",
                        $"\n• {Profiles.Profiles.Count} swap profile(s) will be deleted.");
        text += L.T("\n\nNão dá para desfazer. Se quiser guardar uma cópia, clique em \"Não\" e use antes \"Exportar biblioteca\" no menu ⋯.",
                    "\n\nThis cannot be undone. To keep a copy, click \"No\" and use \"Export library\" in the ⋯ menu first.");

        if (MessageBox.Show(text, L.T("Limpar biblioteca", "Clear library"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;

        try
        {
            _swaps.RevertAll();
            foreach (var r in Added.Records.ToList()) Added.Remove(r);
            SelectedSkin = null;
            foreach (var s in _library.Skins.ToList()) _library.Remove(s);
            Profiles.DeleteAll();
            Status = L.T("Biblioteca apagada.", "Library cleared.");
            Toasts.Show(Status);
        }
        catch (Exception e) when (e is SwapException or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            // ex.: jogo aberto no modo IMG; o que não foi apagado continua na lista
            Toasts.Show(e.Message, ToastKind.Error);
        }

        _undo.Clear();
        UndoLastCommand.NotifyCanExecuteChanged();
        _library.Reload();
        ReloadSkins();
        RefreshSwaps();
        RefreshAdded();
    }
}
