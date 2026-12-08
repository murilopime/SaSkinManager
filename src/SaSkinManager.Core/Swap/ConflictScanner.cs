using SaSkinManager.Core.Game;

namespace SaSkinManager.Core.Swap;

/// <summary>
/// Procura, na pasta modloader, arquivos de OUTROS mods com o mesmo nome dos modelos de personagem.
/// Quando dois mods trazem o mesmo arquivo, só um deles vale no jogo.
/// </summary>
public sealed class ConflictScanner
{
    private readonly Dictionary<string, SortedSet<string>> _byFile = new(StringComparer.OrdinalIgnoreCase);

    public static ConflictScanner Scan(GameInstall game)
    {
        var scanner = new ConflictScanner();
        if (!Directory.Exists(game.ModloaderDir)) return scanner;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        try
        {
            foreach (var path in Directory.EnumerateFiles(game.ModloaderDir, "*", options))
            {
                var ext = Path.GetExtension(path);
                if (!ext.Equals(".dff", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".txd", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = Path.GetRelativePath(game.ModloaderDir, path).Split(Path.DirectorySeparatorChar);
                // os nossos arquivos não contam; pastas começadas com "." são ignoradas pelo Mod Loader;
                // peças em "player.img" são do CJ, não de personagens
                if (parts.Length > 1 && parts[0].Equals(SwapService.ModloaderFolderName, StringComparison.OrdinalIgnoreCase)) continue;
                if (parts.Any(p => p.StartsWith('.'))) continue;
                if (parts.Any(p => p.Equals("player.img", StringComparison.OrdinalIgnoreCase))) continue;

                var file = parts[^1];
                if (!scanner._byFile.TryGetValue(file, out var mods))
                    scanner._byFile[file] = mods = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                mods.Add(parts.Length > 1 ? parts[0] : "modloader");
            }
        }
        catch (IOException) { }
        return scanner;
    }

    /// <summary>Pastas de outros mods que trazem o .dff ou o .txd deste personagem.</summary>
    public IReadOnlyList<string> For(GameModel model)
    {
        if (model.Kind != ModelKind.Ped) return Array.Empty<string>();
        var mods = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in new[] { model.ModelName + ".dff", model.TxdName + ".txd" })
            if (_byFile.TryGetValue(file, out var found)) mods.UnionWith(found);
        return mods.ToList();
    }
}
