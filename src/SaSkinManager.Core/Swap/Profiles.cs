using System.IO.Compression;
using System.Text.Json;
using SaSkinManager.Core.Game;
using SaSkinManager.Core.Library;

namespace SaSkinManager.Core.Swap;

public sealed class ProfileEntry
{
    public string TargetKey { get; init; } = "";
    public string TargetName { get; init; } = "";
    /// <summary>Personagem principal (cutscenes/variações apontam para ele).</summary>
    public string? GroupKey { get; init; }
    public string SkinId { get; init; } = "";
    public string SkinName { get; init; } = "";
}

/// <summary>Conjunto de trocas salvo com um nome.</summary>
public sealed class SwapProfile
{
    public string Name { get; set; } = "";
    public DateTime SavedAt { get; set; }
    public List<ProfileEntry> Entries { get; set; } = new();
}

public sealed record ProfileApplyResult(List<SwapRecord> Applied, List<string> Skipped);

/// <summary>Perfis de trocas, salvos em profiles.json; podem ser exportados num .zip junto com as skins.</summary>
public sealed class ProfileStore
{
    public const string ZipMarker = "saskinmanager-profile.json";

    private readonly SkinLibrary _library;
    private readonly string _file;
    private readonly List<SwapProfile> _profiles = new();

    public ProfileStore(AppPaths paths, SkinLibrary library)
    {
        _library = library;
        _file = Path.Combine(paths.Root, "profiles.json");
        if (File.Exists(_file))
        {
            try { _profiles = JsonSerializer.Deserialize<List<SwapProfile>>(File.ReadAllText(_file)) ?? new(); }
            catch (JsonException) { _profiles = new(); }
        }
    }

    public IReadOnlyList<SwapProfile> Profiles => _profiles;

    public SwapProfile? Find(string name) =>
        _profiles.FirstOrDefault(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Guarda as trocas ativas. Um perfil com o mesmo nome é substituído.</summary>
    public SwapProfile SaveCurrent(string name, IReadOnlyList<SwapRecord> records)
    {
        name = name.Trim();
        if (name.Length == 0) throw new SwapException(L.T("Dê um nome ao perfil.", "Give the profile a name."));
        if (records.Count == 0) throw new SwapException(L.T("Não há trocas ativas para salvar.", "There are no active swaps to save."));
        var profile = new SwapProfile
        {
            Name = name,
            SavedAt = DateTime.Now,
            Entries = records.Select(r => new ProfileEntry
            {
                TargetKey = r.TargetKey,
                TargetName = r.TargetName,
                GroupKey = r.GroupKey,
                SkinId = r.SkinId,
                SkinName = r.SkinName,
            }).ToList(),
        };
        Put(profile);
        return profile;
    }

    public void Delete(SwapProfile profile)
    {
        _profiles.Remove(profile);
        Save();
    }

    public void DeleteAll()
    {
        _profiles.Clear();
        Save();
    }

    /// <summary>
    /// Deixa o jogo como o perfil: desfaz todas as trocas e aplica as do perfil. Entradas cuja skin saiu
    /// da biblioteca, ou cujo personagem não existe neste jogo, são puladas. Se nada puder ser aplicado,
    /// as trocas atuais ficam como estão.
    /// </summary>
    public ProfileApplyResult Apply(SwapProfile profile, SwapService swaps, IEnumerable<GameModel> catalog, SwapMode mode)
    {
        var models = new Dictionary<string, GameModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in catalog) models.TryAdd(m.Key, m);

        var plan = new List<(GameModel Target, LibrarySkin Skin, GameModel? Group)>();
        var skipped = new List<string>();
        foreach (var e in profile.Entries)
        {
            var skin = _library.Skins.FirstOrDefault(s => s.Id == e.SkinId);
            if (skin is null) { skipped.Add(L.T($"{e.TargetName}: a skin \"{e.SkinName}\" não está na biblioteca", $"{e.TargetName}: skin \"{e.SkinName}\" is not in the library")); continue; }
            if (!models.TryGetValue(e.TargetKey, out var target)) { skipped.Add(L.T($"{e.TargetName}: não existe neste jogo", $"{e.TargetName}: not found in this game")); continue; }
            GameModel? group = null;
            if (e.GroupKey is { } g && !g.Equals(e.TargetKey, StringComparison.OrdinalIgnoreCase)) models.TryGetValue(g, out group);
            plan.Add((target, skin, group));
        }
        if (plan.Count == 0)
            throw new SwapException(L.T("Nenhuma troca deste perfil pode ser aplicada.", "None of this profile's swaps can be applied.")
                + (skipped.Count > 0 ? "\n" + string.Join("\n", skipped.Take(5)) : ""));

        swaps.RevertAll();
        var applied = new List<SwapRecord>();
        foreach (var (target, skin, group) in plan)
        {
            try { applied.Add(swaps.Apply(target, skin, mode, group)); }
            catch (Exception e) when (e is SwapException or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                skipped.Add($"{target.DisplayName}: {e.Message}");
            }
        }
        return new ProfileApplyResult(applied, skipped);
    }

    /// <summary>Salva o perfil e as skins que ele usa num .zip, para guardar ou mandar para alguém.</summary>
    public void Export(SwapProfile profile, string zipPath)
    {
        var tmp = zipPath + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry(ZipMarker).Open()))
                w.Write(JsonSerializer.Serialize(profile, AppPaths.Json));
            var ids = profile.Entries.Select(e => e.SkinId).ToHashSet();
            foreach (var s in _library.Skins.Where(s => ids.Contains(s.Id)))
                foreach (var f in s.Files.Append("skin.json"))
                {
                    var src = _library.FilePath(s, f);
                    if (File.Exists(src)) zip.CreateEntryFromFile(src, $"{s.Id}/{f}", CompressionLevel.Optimal);
                }
        }
        File.Move(tmp, zipPath, overwrite: true);
    }

    public static bool IsProfileZip(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            return zip.GetEntry(ZipMarker) is not null;
        }
        catch (InvalidDataException) { return false; }
    }

    /// <summary>
    /// Importa as skins (as que ainda não existem) e o perfil. Não aplica nada no jogo.
    /// Um nome repetido ganha um número, para não apagar um perfil já salvo.
    /// </summary>
    public (SwapProfile Profile, int SkinsAdded) Import(string zipPath)
    {
        if (!IsProfileZip(zipPath))
            throw new SwapException(L.T("Este .zip não é um perfil do SA Skin Manager.", "This .zip is not an SA Skin Manager profile."));
        SwapProfile? profile;
        using (var zip = ZipFile.OpenRead(zipPath))
        using (var r = new StreamReader(zip.GetEntry(ZipMarker)!.Open()))
        {
            try { profile = JsonSerializer.Deserialize<SwapProfile>(r.ReadToEnd()); }
            catch (JsonException) { profile = null; }
        }
        if (profile?.Entries is null || profile.Entries.Count == 0 || string.IsNullOrWhiteSpace(profile.Name))
            throw new SwapException(L.T("O perfil dentro do .zip está vazio ou danificado.", "The profile inside the .zip is empty or damaged."));

        var added = _library.ImportBackup(zipPath).Added;
        var name = profile.Name.Trim();
        for (int i = 2; Find(name) is not null; i++) name = $"{profile.Name.Trim()} ({i})";
        profile.Name = name;
        Put(profile);
        return (profile, added);
    }

    private void Put(SwapProfile profile)
    {
        _profiles.RemoveAll(p => p.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase));
        _profiles.Add(profile);
        _profiles.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        Save();
    }

    private void Save()
    {
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_profiles, AppPaths.Json));
        File.Move(tmp, _file, true);
    }
}
