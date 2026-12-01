using System.Runtime.InteropServices;
using Ruedi.Apps.Core;
using Ruedi.Core.Imaging;
using Ruedi.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Ruedi.Apps;

/// <summary>
/// Reads shell:AppsFolder — the same virtual folder Start's "All apps" is built from. It contains both
/// classic desktop apps (from Start menu shortcuts) and packaged Store/MSIX apps.
/// All members must be called on an STA thread (see <see cref="StaWorker"/>).
/// </summary>
internal static unsafe class ShellAppsFolder
{
    private const string AppsFolder = "shell:AppsFolder";

    /// <summary>System.AppUserModel.PackageFamilyName (propkey.h); not part of CsWin32's metadata.</summary>
    private static readonly PROPERTYKEY PackageFamilyNameKey = new()
    {
        fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
        pid = 17,
    };

    public static List<AppTarget> Enumerate()
    {
        var apps = new List<AppTarget>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var folder = CreateItem(AppsFolder);
        if (folder is null)
        {
            return apps;
        }

        try
        {
            var bhid = PInvoke.BHID_EnumItems;
            var iid = typeof(IEnumShellItems).GUID;
            folder.BindToHandler(null, &bhid, &iid, out var ppv);
            var enumerator = (IEnumShellItems)Marshal.GetObjectForIUnknown((nint)ppv);
            Marshal.Release((nint)ppv);
            try
            {
                var buffer = new IShellItem[1];
                while (true)
                {
                    enumerator.Next(buffer, out var fetched);
                    if (fetched == 0)
                    {
                        break;
                    }

                    var item = buffer[0];
                    try
                    {
                        var id = GetDisplayName(item, SIGDN.SIGDN_PARENTRELATIVEPARSING);
                        var name = GetDisplayName(item, SIGDN.SIGDN_NORMALDISPLAY);
                        if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name) && seen.Add(id))
                        {
                            apps.Add(new AppTarget(
                                id,
                                name,
                                GetStringProperty(item, PInvoke.PKEY_Link_TargetParsingPath),
                                GetStringProperty(item, PackageFamilyNameKey)));
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(item);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(folder);
        }

        return apps;
    }

    /// <summary>Extracts the icon Start shows for the app, at <paramref name="size"/> physical pixels.</summary>
    public static IconPixels? GetIcon(string id, int size) => ShellIcons.Get($"{AppsFolder}\\{id}", size);

    private static IShellItem? CreateItem(string parsingName)
    {
        var iid = typeof(IShellItem).GUID;
        fixed (char* name = parsingName)
        {
            var hr = PInvoke.SHCreateItemFromParsingName(name, null, &iid, out var obj);
            return hr.Succeeded ? (IShellItem)obj : null;
        }
    }

    /// <summary>Reads a string property; null when the item doesn't have it (the common case).</summary>
    private static string? GetStringProperty(IShellItem item, in PROPERTYKEY key)
    {
        if (item is not IShellItem2 item2)
        {
            return null;
        }

        try
        {
            PWSTR value;
            fixed (PROPERTYKEY* pKey = &key)
            {
                item2.GetString(pKey, &value);
            }

            try
            {
                var text = value.ToString();
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            finally
            {
                Marshal.FreeCoTaskMem((nint)value.Value);
            }
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static string GetDisplayName(IShellItem item, SIGDN kind)
    {
        try
        {
            PWSTR pwsz;
            item.GetDisplayName(kind, &pwsz);
            try
            {
                return pwsz.ToString();
            }
            finally
            {
                Marshal.FreeCoTaskMem((nint)pwsz.Value);
            }
        }
        catch (COMException)
        {
            return string.Empty;
        }
    }
}
