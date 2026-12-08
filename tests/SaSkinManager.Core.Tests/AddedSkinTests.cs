using SaSkinManager.Core.Game;
using SaSkinManager.Core.Library;
using SaSkinManager.Core.Swap;
using Xunit;

namespace SaSkinManager.Core.Tests;

public class AddedSkinTests
{
    private static (AddedSkinService Service, SkinLibrary Library, string Root, AppPaths Paths) Setup(TempDir t, bool modloader = true)
    {
        var root = Fake.Game(t, modloader);
        var paths = new AppPaths(t.Combine("data"));
        var library = new SkinLibrary(paths);
        return (new AddedSkinService(GameInstall.Open(root), library, paths), library, root, paths);
    }

    private static LibrarySkin Import(TempDir t, SkinLibrary library, string name)
    {
        var dir = t.Combine("src-" + Guid.NewGuid().ToString("N"), name); // a skin ganha o nome da pasta
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, name + ".dff"), Fake.Dff(100, 7));
        File.WriteAllBytes(Path.Combine(dir, name + ".txd"), Fake.Txd8888(name, 4, 4, 1, 2, 3));
        return library.Import(new[] { dir }).Imported.Single();
    }

    [Fact]
    public void Adds_to_both_folders_and_removes_without_touching_other_files()
    {
        using var t = new TempDir();
        var (service, library, root, paths) = Setup(t);
        Directory.CreateDirectory(Path.Combine(root, "skin.img"));
        File.WriteAllText(Path.Combine(root, "skin.img", "outra.dff"), "x");
        var skin = Import(t, library, "Niko Bellic");

        var r = service.Add(skin);

        Assert.Equal("nikobel", r.ModelName);
        Assert.True(File.Exists(Path.Combine(root, "skin.img", "nikobel.dff")));
        Assert.True(File.Exists(Path.Combine(root, "skin.img", "nikobel.txd")));
        Assert.True(File.Exists(Path.Combine(root, "modloader", "SaSkinManager", "_added", "nikobel.dff")));
        Assert.Throws<SwapException>(() => service.Add(skin));
        var reloaded = new AddedSkinService(GameInstall.Open(root), library, paths);
        Assert.Equal("nikobel", Assert.Single(reloaded.Records).ModelName);

        reloaded.Remove(reloaded.Records[0]);

        Assert.False(File.Exists(Path.Combine(root, "skin.img", "nikobel.dff")));
        Assert.False(Directory.Exists(Path.Combine(root, "modloader", "SaSkinManager", "_added")));
        Assert.True(File.Exists(Path.Combine(root, "skin.img", "outra.dff")));
        Assert.Empty(reloaded.Records);
    }

    [Fact]
    public void Never_reuses_a_name_that_exists_in_the_game()
    {
        using var t = new TempDir();
        var (service, library, _, _) = Setup(t);

        Assert.Equal("sweet2", service.Add(Import(t, library, "Sweet")).ModelName);
        Assert.Equal("ballas2", service.Add(Import(t, library, "ballas1")).ModelName);
    }

    [Theory]
    [InlineData("Tommy Vercetti", "tommyve")]
    [InlineData("João #2", "joao2")]
    [InlineData("★★", "skin")]
    public void Sanitizes_names(string title, string expected) => Assert.Equal(expected, AddedSkinService.Sanitize(title));

    [Fact]
    public void Needs_mod_loader()
    {
        using var t = new TempDir();
        var (service, library, root, _) = Setup(t, modloader: false);
        Assert.Throws<SwapException>(() => service.Add(Import(t, library, "niko")));
        Assert.False(Directory.Exists(Path.Combine(root, "skin.img")));
    }
}
