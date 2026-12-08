using System.Text.Json;
using SaSkinManager.Core.Formats;
using SaSkinManager.Core.Game;
using SaSkinManager.Core.Library;

namespace SaSkinManager.Core.Swap;

public sealed class AddedSkinRecord
{
    public string SkinId { get; init; } = "";
    public string SkinName { get; init; } = "";
    /// <summary>Nome do modelo dentro do jogo (até 7 caracteres), como aparece no Skin Selector.</summary>
    public string ModelName { get; init; } = "";
    public DateTime AddedAt { get; init; }
}

/// <summary>
/// Adiciona skins ao jogo sem substituir nenhuma, para usar com o Skin Selector (CLEO, de Ryosuke):
/// <list type="bullet">
/// <item>&lt;jogo&gt;\skin.img\ é a pasta que o Skin Selector lê para montar a lista de skins adicionadas;</item>
/// <item>modloader\SaSkinManager\_added\ faz o Mod Loader carregar os modelos no jogo.</item>
/// </list>
/// </summary>
public sealed class AddedSkinService
{
    /// <summary>Limite do jogo para o nome de um personagem especial.</summary>
    public const int MaxNameLength = 7;
    /// <summary>Limite de skins adicionadas do Skin Selector.</summary>
    public const int MaxSkins = 256;
    public const string SelectorFolderName = "skin.img";
    public const string ModloaderSubFolder = "_added";

    private readonly GameInstall _game;
    private readonly SkinLibrary _library;
    private readonly string _file;
    private readonly List<AddedSkinRecord> _records = new();

    public AddedSkinService(GameInstall game, SkinLibrary library, AppPaths paths)
    {
        _game = game;
        _library = library;
        _file = Path.Combine(paths.GameDataDir(game.Root), "added.json");
        if (File.Exists(_file))
        {
            try { _records = JsonSerializer.Deserialize<List<AddedSkinRecord>>(File.ReadAllText(_file)) ?? new(); }
            catch (JsonException) { _records = new(); }
        }
    }

    public IReadOnlyList<AddedSkinRecord> Records => _records;
    public string SelectorDir => Path.Combine(_game.Root, SelectorFolderName);
    public string ModloaderDir => Path.Combine(_game.ModloaderDir, SwapService.ModloaderFolderName, ModloaderSubFolder);

    /// <summary>Há um script do Skin Selector (skin*.cs) na pasta CLEO?</summary>
    public bool HasSkinSelector
    {
        get
        {
            var cleo = Path.Combine(_game.Root, "CLEO");
            return Directory.Exists(cleo) && Directory.EnumerateFiles(cleo, "skin*.cs").Any();
        }
    }

    public AddedSkinRecord? FindBySkin(string skinId) => _records.FirstOrDefault(r => r.SkinId == skinId);

    public AddedSkinRecord Add(LibrarySkin skin)
    {
        if (!_game.HasModloader)
            throw new SwapException(L.T(
                "Para adicionar skins é preciso o Mod Loader (modloader.asi + pasta modloader).",
                "Adding skins needs Mod Loader (modloader.asi + modloader folder)."));
        if (skin.Kind != SkinKind.Ped || skin.DffFile is null || skin.TxdFile is null)
            throw new SwapException(L.T("Esta skin precisa ter um .dff e um .txd.", "This skin needs a .dff and a .txd."));
        if (FindBySkin(skin.Id) is { } existing)
            throw new SwapException(L.T($"Essa skin já está no jogo com o nome \"{existing.ModelName}\".",
                                        $"This skin is already in the game as \"{existing.ModelName}\"."));
        if (_records.Count >= MaxSkins)
            throw new SwapException(L.T($"O Skin Selector aceita no máximo {MaxSkins} skins adicionadas.",
                                        $"Skin Selector takes at most {MaxSkins} added skins."));
        if (File.Exists(SelectorDir))
            throw new SwapException(L.T(
                "Na pasta do jogo, \"skin.img\" é um arquivo, não uma pasta. Esta versão do Skin Selector não é suportada.",
                "In the game folder, \"skin.img\" is a file, not a folder. This Skin Selector version is not supported."));

        var dff = _library.ReadFile(skin, skin.DffFile);
        var txd = _library.ReadFile(skin, skin.TxdFile);
        var name = FreeName(skin.Name);

        foreach (var dir in new[] { SelectorDir, ModloaderDir })
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".dff"), dff);
            File.WriteAllBytes(Path.Combine(dir, name + ".txd"), txd);
        }

        var record = new AddedSkinRecord { SkinId = skin.Id, SkinName = skin.Name, ModelName = name, AddedAt = DateTime.Now };
        _records.Add(record);
        Save();
        return record;
    }

    /// <summary>Apaga só os arquivos que o programa copiou. A pasta skin.img do jogo é mantida.</summary>
    public void Remove(AddedSkinRecord record)
    {
        foreach (var dir in new[] { SelectorDir, ModloaderDir })
        foreach (var ext in new[] { ".dff", ".txd" })
        {
            var path = Path.Combine(dir, record.ModelName + ext);
            if (File.Exists(path)) File.Delete(path);
        }
        if (Directory.Exists(ModloaderDir) && !Directory.EnumerateFileSystemEntries(ModloaderDir).Any())
            Directory.Delete(ModloaderDir);
        _records.Remove(record);
        Save();
    }

    /// <summary>Só letras sem acento e números, até 7 caracteres.</summary>
    public static string Sanitize(string title)
    {
        var chars = title.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => char.IsAsciiLetterOrDigit(c))
            .Take(MaxNameLength)
            .ToArray();
        return chars.Length == 0 ? "skin" : new string(chars).ToLowerInvariant();
    }

    /// <summary>
    /// Nome que não existe no jogo nem na pasta skin.img: um nome repetido substituiria um modelo
    /// do jogo (ou fecharia o jogo).
    /// </summary>
    internal string FreeName(string title)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var img in new[] { "gta3.img", "gta_int.img", "player.img", "cutscene.img" })
        {
            var path = _game.ImgPath(img);
            if (!File.Exists(path)) continue;
            using var archive = ImgArchive.Open(path);
            foreach (var e in archive.Entries) used.Add(Path.GetFileNameWithoutExtension(e.Name));
        }
        if (File.Exists(_game.PedsIdePath))
            foreach (var m in PedCatalog.FromIdeFile(_game.PedsIdePath)) used.Add(m.ModelName);
        if (Directory.Exists(SelectorDir))
            foreach (var f in Directory.EnumerateFiles(SelectorDir)) used.Add(Path.GetFileNameWithoutExtension(f));
        foreach (var r in _records) used.Add(r.ModelName);

        var baseName = Sanitize(title);
        if (!used.Contains(baseName)) return baseName;
        for (int i = 2; ; i++)
        {
            var suffix = i.ToString();
            var name = baseName[..Math.Min(baseName.Length, MaxNameLength - suffix.Length)] + suffix;
            if (!used.Contains(name)) return name;
        }
    }

    private void Save()
    {
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_records, AppPaths.Json));
        File.Move(tmp, _file, true);
    }
}
