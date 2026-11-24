using Segra.Backend.Games;
using Xunit;

namespace Segra.Tests;

public class GameDetectionTests
{
    [Theory]
    [InlineData("D:/SteamLibrary/steamapps/common/VRChat/start_protected_game.exe")]
    [InlineData(@"D:\SteamLibrary\steamapps\common\VRChat\start_protected_game.exe")]
    [InlineData("D:/Games/Space Marine 2/Start_Protected_Game.EXE")]
    public void Anti_cheat_bootstrapper_is_a_launcher(string exePath)
    {
        Assert.True(GameDetectionService.IsAntiCheatLauncher(exePath));
    }

    [Theory]
    [InlineData("D:/SteamLibrary/steamapps/common/VRChat/VRChat.exe")]
    [InlineData("D:/Riot Games/League of Legends/Game/League of Legends.exe")]
    [InlineData("D:/start_protected_game.exe/game.exe")]
    [InlineData("")]
    public void Games_are_not_anti_cheat_launchers(string exePath)
    {
        Assert.False(GameDetectionService.IsAntiCheatLauncher(exePath));
    }
}
