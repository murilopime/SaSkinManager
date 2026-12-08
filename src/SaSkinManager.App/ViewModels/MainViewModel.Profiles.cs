using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SaSkinManager.Core;
using SaSkinManager.Core.Swap;

namespace SaSkinManager.App.ViewModels;

public sealed record ProfileItem(SwapProfile Profile)
{
    public string Name => Profile.Name;
    public string Details => L.T($"{Profile.Entries.Count} troca(s) · salvo em {Profile.SavedAt:dd/MM/yyyy}",
                                 $"{Profile.Entries.Count} swap(s) · saved {Profile.SavedAt:yyyy-MM-dd}");
    public string Preview => string.Join("\n", Profile.Entries.Take(12).Select(e => $"{e.TargetName} → {e.SkinName}"))
        + (Profile.Entries.Count > 12 ? "\n…" : "");
}

/// <summary>Perfis de trocas e aviso de conflito com outros mods.</summary>
public sealed partial class MainViewModel
{
    // ---- conflitos ----

    private ConflictScanner? _conflicts;

    public string? ConflictText
    {
        get
        {
            if (SelectedPed is null || _conflicts is null) return null;
            var mods = _conflicts.For(SelectedPed.Model);
            if (mods.Count == 0) return null;
            var list = string.Join(", ", mods.Take(4)) + (mods.Count > 4 ? "…" : "");
            return L.T($"⚠ Outro mod também altera este personagem: {list}. Só um dos dois vai aparecer no jogo.",
                       $"⚠ Another mod also changes this character: {list}. Only one of them will show in the game.");
        }
    }

    /// <summary>Relê a pasta modloader (os outros mods podem mudar com o programa aberto).</summary>
    public async void RefreshConflicts()
    {
        _conflicts = await Task.Run(() => ConflictScanner.Scan(_game));
        OnPropertyChanged(nameof(ConflictText));

        ConflictList.Clear();
        foreach (var p in Peds)
        {
            var mods = _conflicts.For(p.Model);
            if (mods.Count > 0) ConflictList.Add($"{p.Title} ({p.Model.ModelName}): {string.Join(", ", mods)}");
        }
        OnPropertyChanged(nameof(HasConflicts));
        OnPropertyChanged(nameof(DrawerTitle));
    }

    public ObservableCollection<string> ConflictList { get; } = new();
    public bool HasConflicts => ConflictList.Count > 0;

    // ---- perfis ----

    private ProfileStore? _profileStore;
    private ProfileStore Profiles => _profileStore ??= new ProfileStore(App.Paths, _library);

    public ObservableCollection<ProfileItem> ProfileItems { get; } = new();
    public bool HasProfiles => ProfileItems.Count > 0;

    [ObservableProperty] private string _newProfileName = "";
    /// <summary>Resultado da última ação, mostrado dentro da janela de perfis.</summary>
    [ObservableProperty] private string _profileMessage = "";

    public void OpenProfiles()
    {
        ProfileMessage = "";
        RefreshProfiles();
    }

    private void RefreshProfiles()
    {
        ProfileItems.Clear();
        foreach (var p in Profiles.Profiles) ProfileItems.Add(new ProfileItem(p));
        OnPropertyChanged(nameof(HasProfiles));
    }

    private void Report(string message, ToastKind kind = ToastKind.Success)
    {
        ProfileMessage = message;
        Status = message.Split('\n')[0];
        Toasts.Show(message, kind);
    }

    private void ProfileAction(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is SwapException or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            Report(e.Message, ToastKind.Error);
        }
        RefreshProfiles();
    }

    [RelayCommand]
    private void SaveProfile() => ProfileAction(() =>
    {
        if (Profiles.Find(NewProfileName) is { } old && !Confirm(
                L.T($"Já existe o perfil \"{old.Name}\". Substituir pelas trocas atuais?", $"Profile \"{old.Name}\" already exists. Replace it with the current swaps?")))
            return;
        var p = Profiles.SaveCurrent(NewProfileName, _swaps.Manifest.Records);
        NewProfileName = "";
        Report(L.T($"Perfil \"{p.Name}\" salvo.", $"Profile \"{p.Name}\" saved."));
    });

    [RelayCommand]
    private void ApplyProfile(ProfileItem item) => ProfileAction(() =>
    {
        int current = _swaps.Manifest.Records.Count;
        if (current > 0 && !Confirm(L.T(
                $"Aplicar o perfil \"{item.Name}\"? As {current} troca(s) ativa(s) serão substituídas pelas do perfil.",
                $"Apply profile \"{item.Name}\"? The {current} active swap(s) will be replaced by the profile's.")))
            return;
        try
        {
            var r = Profiles.Apply(item.Profile, _swaps, Peds.Select(p => p.Model), SelectedMode.Mode);
            var message = L.T($"Perfil \"{item.Name}\" aplicado: {r.Applied.Count} troca(s).", $"Profile \"{item.Name}\" applied: {r.Applied.Count} swap(s).");
            if (r.Skipped.Count > 0)
                message += L.T($"\nNão aplicadas: {r.Skipped.Count}\n", $"\nSkipped: {r.Skipped.Count}\n") + string.Join("\n", r.Skipped.Take(4));
            Report(message, r.Skipped.Count > 0 ? ToastKind.Info : ToastKind.Success);
        }
        finally
        {
            // o "desfazer" antigo não vale mais depois de trocar o conjunto inteiro
            _undo.Clear();
            RefreshSwaps();
        }
    });

    [RelayCommand]
    private void DeleteProfile(ProfileItem item) => ProfileAction(() =>
    {
        if (!Confirm(L.T($"Apagar o perfil \"{item.Name}\"? As skins e as trocas ativas não mudam.",
                         $"Delete profile \"{item.Name}\"? Skins and active swaps are not changed."))) return;
        Profiles.Delete(item.Profile);
        Report(L.T($"Perfil \"{item.Name}\" apagado.", $"Profile \"{item.Name}\" deleted."));
    });

    [RelayCommand]
    private void ExportProfile(ProfileItem item) => ProfileAction(() =>
    {
        var safe = string.Concat(item.Name.Split(Path.GetInvalidFileNameChars()));
        var dlg = new SaveFileDialog
        {
            Title = L.T("Exportar perfil", "Export profile"),
            Filter = L.T("Perfil do SA Skin Manager (*.zip)|*.zip", "SA Skin Manager profile (*.zip)|*.zip"),
            FileName = $"perfil-{safe}.zip",
        };
        if (dlg.ShowDialog() != true) return;
        Profiles.Export(item.Profile, dlg.FileName);
        Report(L.T($"Perfil \"{item.Name}\" exportado com as skins.", $"Profile \"{item.Name}\" exported with its skins."));
    });

    [RelayCommand]
    private void ImportProfile()
    {
        var dlg = new OpenFileDialog
        {
            Title = L.T("Importar perfil", "Import profile"),
            Filter = L.T("Perfil do SA Skin Manager (*.zip)|*.zip", "SA Skin Manager profile (*.zip)|*.zip"),
        };
        if (dlg.ShowDialog() == true) ImportProfileZip(dlg.FileName);
    }

    private void ImportProfileZip(string path) => ProfileAction(() =>
    {
        var (p, added) = Profiles.Import(path);
        ReloadSkins();
        Report(L.T($"Perfil \"{p.Name}\" importado ({added} skin(s) nova(s)). Aplique-o em Perfis.",
                   $"Profile \"{p.Name}\" imported ({added} new skin(s)). Apply it in Profiles."));
    });

    private static bool Confirm(string text) =>
        MessageBox.Show(text, L.T("Perfis", "Profiles"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
}
