using GameLauncher.Infrastructure.Platforms.Steam;
using Xunit;

namespace GameLauncher.Tests;

public class VdfParserTests
{
    [Fact]
    public void Parse_SimpleKeyValue_ReadsValue()
    {
        var vdf = """
            "AppState"
            {
                "appid"		"730"
                "name"		"Counter-Strike 2"
            }
            """;

        var root = VdfParser.Parse(vdf);

        Assert.Equal("730", root["AppState"]?.GetString("appid"));
        Assert.Equal("Counter-Strike 2", root["AppState"]?.GetString("name"));
    }

    [Fact]
    public void Parse_NestedBlocks_ReadsLibraryFolders()
    {
        var vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Games\\SteamLibrary"
                }
                "1"
                {
                    "path"		"D:\\SteamLibrary"
                }
            }
            """;

        var root = VdfParser.Parse(vdf);
        var libraries = root["libraryfolders"]!;

        Assert.Equal(2, libraries.Children.Count);
        Assert.Equal(@"C:\Games\SteamLibrary", libraries["0"]!.GetString("path"));
        Assert.Equal(@"D:\SteamLibrary", libraries["1"]!.GetString("path"));
    }

    [Fact]
    public void Parse_LineComment_IsIgnored()
    {
        var vdf = """
            // isso é um comentário
            "AppState"
            {
                "appid"		"730" // comentário no final da linha
            }
            """;

        var root = VdfParser.Parse(vdf);

        Assert.Equal("730", root["AppState"]?.GetString("appid"));
    }
}
