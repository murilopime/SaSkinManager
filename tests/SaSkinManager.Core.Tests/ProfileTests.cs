using SaSkinManager.Core.Game;
using SaSkinManager.Core.Library;
using SaSkinManager.Core.Swap;
using Xunit;

namespace SaSkinManager.Core.Tests;

public class ProfileTests
{
    private sealed record Env(GameInstall Game, AppPaths Paths, SkinLibrary Library, SwapService Swaps, ProfileStore Profiles, string Root);

    private static Env Setup(TempDir t, string data = "data")
    {
        var root = Directory.Exists(t.Combine("game")) ? t.Combine("game") : Fake.Game(t, modloader: true);
        var game = GameInstall.Open(root);
        var paths = new AppPaths(t.Combine(data));
        var library = new SkinLibrary(paths);
        var swaps = new SwapService(game, library, paths) { IsGameRunning = () => false };
        return new Env(game, paths, library, swaps, new ProfileStore(paths, library), root);
    }

    private static LibrarySkin Import(TempDir t, SkinLibrary library, string name)
    {
        var dir = t.Combine("src-" + Guid.NewGuid().ToString("N"), name);
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, name + ".dff"), Fake.Dff(100, 7));
        File.WriteAllBytes(Path.Combine(dir, name + ".txd"), Fake.Txd8888(name, 4, 4, 1, 2, 3));
        return library.Import(new[] { dir }).Imported.Single();
    }

    private static GameModel Ped(string name) => new() { ModelName = name, TxdName = name, DisplayName = name, Kind = ModelKind.Ped };

    private static string Installed(Env e, string model) => Path.Combine(e.Root, "modloader", "SaSkinManager", model, model + ".dff");

    [Fact]
    public void Saves_and_applies_a_profile_replacing_current_swaps()
    {
        using var t = new TempDir();
        var e = Setup(t);
        var niko = Import(t, e.Library, "niko");
        e.Swaps.Apply(Ped("sweet"), niko, SwapMode.Auto);
        e.Profiles.SaveCurrent(" Meu ", e.Swaps.Manifest.Records);
        e.Swaps.RevertAll();
        e.Swaps.Apply(Ped("fam1"), niko, SwapMode.Auto);

        var reloaded = new ProfileStore(e.Paths, e.Library);
        var result = reloaded.Apply(reloaded.Find("meu")!, e.Swaps, new[] { Ped("sweet"), Ped("fam1") }, SwapMode.Auto);

        Assert.Empty(result.Skipped);
        Assert.Equal("ped:sweet", Assert.Single(e.Swaps.Manifest.Records).TargetKey);
        Assert.True(File.Exists(Installed(e, "sweet")));
        Assert.False(File.Exists(Installed(e, "fam1")));
    }

    [Fact]
    public void Keeps_current_swaps_when_nothing_can_be_applied()
    {
        using var t = new TempDir();
        var e = Setup(t);
        var niko = Import(t, e.Library, "niko");
        e.Swaps.Apply(Ped("sweet"), niko, SwapMode.Auto);
        var profile = e.Profiles.SaveCurrent("a", e.Swaps.Manifest.Records);

        Assert.Throws<SwapException>(() => e.Profiles.Apply(profile, e.Swaps, new[] { Ped("fam1") }, SwapMode.Auto));

        Assert.Single(e.Swaps.Manifest.Records);
        Assert.True(File.Exists(Installed(e, "sweet")));
    }

    [Fact]
    public void Exports_with_skins_and_imports_into_another_library()
    {
        using var t = new TempDir();
        var e = Setup(t);
        var niko = Import(t, e.Library, "niko");
        Import(t, e.Library, "naousada");
        e.Swaps.Apply(Ped("sweet"), niko, SwapMode.Auto);
        var zip = t.Combine("p.zip");
        e.Profiles.Export(e.Profiles.SaveCurrent("Amigo", e.Swaps.Manifest.Records), zip);
        e.Swaps.RevertAll();

        var other = Setup(t, "data2");
        var (profile, added) = other.Profiles.Import(zip);

        Assert.Equal(1, added);
        Assert.Equal("niko", Assert.Single(other.Library.Skins).Name);
        Assert.Equal("Amigo", profile.Name);
        Assert.Equal("Amigo (2)", other.Profiles.Import(zip).Profile.Name);
        Assert.Single(other.Profiles.Apply(profile, other.Swaps, new[] { Ped("sweet") }, SwapMode.Auto).Applied);
    }

    [Fact]
    public void Finds_other_mods_that_change_the_same_character()
    {
        using var t = new TempDir();
        var e = Setup(t);
        void Put(params string[] parts)
        {
            var path = Path.Combine(new[] { e.Root, "modloader" }.Concat(parts).ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }
        Put("Pack HD", "skins", "SWEET.dff");
        Put("Outro", "sweet.txd");
        Put("SaSkinManager", "fam1", "fam1.dff");
        Put(".desligado", "fam1.dff");
        Put("CJ", "player.img", "fam1.txd");

        var scanner = ConflictScanner.Scan(e.Game);

        Assert.Equal(new[] { "Outro", "Pack HD" }, scanner.For(Ped("sweet")));
        Assert.Empty(scanner.For(Ped("fam1")));
    }
}
