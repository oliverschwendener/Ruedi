using Windows.ApplicationModel.DataTransfer;

namespace Ruedi.Platform;

/// <summary>Puts text on the clipboard. Must run on the UI thread.</summary>
public static class ClipboardText
{
    public static void Set(string text)
    {
        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(text);
        Clipboard.SetContent(package);
        Clipboard.Flush(); // keep the text available after Ruedi exits
    }
}
