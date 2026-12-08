using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SaSkinManager.App.ViewModels;

/// <summary>Personalização do layout (abas e painéis).</summary>
public sealed partial class MainViewModel
{
    /// <summary>Mostra as setas para mover os painéis.</summary>
    [ObservableProperty] private bool _isEditingLayout;

    public bool HasNoSkins => Skins.Count == 0;

    public bool DrawerOpen
    {
        get => App.Settings.DrawerOpen;
        set
        {
            if (App.Settings.DrawerOpen == value) return;
            App.Settings.DrawerOpen = value;
            App.Settings.Save(App.Paths);
            OnPropertyChanged();
            OnPropertyChanged(nameof(DrawerTitle));
        }
    }

    /// <summary>Cabeçalho da gaveta com o resumo do que está no jogo.</summary>
    public string DrawerTitle => (DrawerOpen ? "▾  " : "▸  ") + Core.L.T(
        $"Instaladas  ·  {SwapGroups.Count} troca(s)  ·  {AddedSkins.Count} adicionada(s)  ·  {ConflictList.Count} conflito(s)",
        $"Installed  ·  {SwapGroups.Count} swap(s)  ·  {AddedSkins.Count} added  ·  {ConflictList.Count} conflict(s)");

    /// <summary>A janela reaplica o layout padrão.</summary>
    public event Action? LayoutReset;

    [RelayCommand]
    private void ToggleLayout() => IsEditingLayout = !IsEditingLayout;

    [RelayCommand]
    private void ResetLayout()
    {
        App.Settings.PanelOrder.Clear();
        App.Settings.PanelSizes.Clear();
        App.Settings.DrawerHeight = 220;
        App.Settings.Save(App.Paths);
        LayoutReset?.Invoke();
    }
}
