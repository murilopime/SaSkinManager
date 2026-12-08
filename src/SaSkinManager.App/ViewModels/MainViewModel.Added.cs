using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.Input;
using SaSkinManager.Core;
using SaSkinManager.Core.Library;
using SaSkinManager.Core.Swap;

namespace SaSkinManager.App.ViewModels;

/// <summary>Skins adicionadas ao jogo (sem substituir nenhuma), usadas pelo Skin Selector.</summary>
public sealed partial class MainViewModel
{
    private AddedSkinService? _addedService;
    private AddedSkinService Added => _addedService ??= new AddedSkinService(_game, _library, App.Paths);

    public ObservableCollection<AddedSkinRecord> AddedSkins { get; } = new();
    public bool HasAddedSkins => AddedSkins.Count > 0;

    private void RefreshAdded()
    {
        AddedSkins.Clear();
        foreach (var r in Added.Records) AddedSkins.Add(r);
        OnPropertyChanged(nameof(HasAddedSkins));
        OnPropertyChanged(nameof(DrawerTitle));
    }

    private bool CanAddToGame() => SelectedSkin is { Skin.Kind: SkinKind.Ped };

    [RelayCommand(CanExecute = nameof(CanAddToGame))]
    private void AddToGame()
    {
        try
        {
            var r = Added.Add(SelectedSkin!.Skin);
            RefreshAdded();
            Status = L.T($"\"{r.SkinName}\" adicionada ao jogo como \"{r.ModelName}\".", $"\"{r.SkinName}\" added to the game as \"{r.ModelName}\".");
            if (Added.HasSkinSelector)
                Toasts.Show(Status + L.T(" Reinicie o jogo e procure em Add-on Actors no Skin Selector.",
                                         " Restart the game and look under Add-on Actors in Skin Selector."), ToastKind.Success);
            else
                Toasts.Show(Status + L.T(" Atenção: não achei o Skin Selector na pasta CLEO; instale-o para usar a skin.",
                                         " Warning: Skin Selector was not found in the CLEO folder; install it to use the skin."), ToastKind.Error);
        }
        catch (Exception e) when (e is SwapException or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            Toasts.Show(e.Message, ToastKind.Error);
        }
    }

    [RelayCommand]
    private void RemoveAdded(AddedSkinRecord record)
    {
        try
        {
            Added.Remove(record);
            Toasts.Show(L.T($"\"{record.SkinName}\" removida do jogo.", $"\"{record.SkinName}\" removed from the game."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Toasts.Show(e.Message, ToastKind.Error);
        }
        RefreshAdded();
    }
}
