using Ruedi.Core.Settings;

namespace Ruedi.Tests;

public class LauncherPlacementTests
{
    // A 1920×1040 work area (taskbar at the bottom), and a second monitor to the right.
    private static readonly PixelRect Primary = new(0, 0, 1920, 1040);
    private static readonly PixelRect Right = new(1920, 0, 2560, 1400);

    [Fact]
    public void NotMoved_CenteredInTheUpperPart() =>
        Assert.Equal((610, 187), LauncherPlacement.Place(Primary, 700, 500, moved: null));

    [Fact]
    public void Moved_OpensWhereItWasMovedTo() =>
        Assert.Equal((100, 50), LauncherPlacement.Place(Primary, 700, 500, new LauncherPosition { X = 100, Y = 50 }));

    [Fact]
    public void MovedToAnotherMonitor_CenteredOnThisOne()
    {
        var movedRight = new LauncherPosition { X = 2000, Y = 100 };

        Assert.Equal((610, 187), LauncherPlacement.Place(Primary, 700, 500, movedRight));
        Assert.Equal((2000, 100), LauncherPlacement.Place(Right, 700, 500, movedRight));
    }

    [Fact]
    public void MovedPartlyOffTheWorkArea_KeptInside() =>
        // E.g. dragged to the bottom-right corner, or the resolution got smaller since.
        Assert.Equal((1220, 540), LauncherPlacement.Place(Primary, 700, 500, new LauncherPosition { X = 1800, Y = 1000 }));

    [Fact]
    public void LargerThanTheWorkArea_StaysAtItsStart() =>
        Assert.Equal((0, 0), LauncherPlacement.Place(new PixelRect(0, 0, 600, 400), 700, 500, new LauncherPosition { X = 10, Y = 10 }));

    [Fact]
    public void NotMoved_TooTallForTheUpperPart_CenteredVertically() =>
        Assert.Equal((610, 20), LauncherPlacement.Place(Primary, 700, 1000, moved: null));

    [Fact]
    public void Settings_RoundTripTheMovedPosition()
    {
        var dir = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            store.TrySave(new LauncherSettings { LauncherPosition = new LauncherPosition { X = -1200, Y = 300 } });

            var loaded = store.Load();

            Assert.Equal(-1200, loaded.LauncherPosition?.X);
            Assert.Equal(300, loaded.LauncherPosition?.Y);
            Assert.Null(new LauncherSettings().LauncherPosition);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
