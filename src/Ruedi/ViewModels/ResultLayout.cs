using CommunityToolkit.Mvvm.ComponentModel;
using Ruedi.Core.Settings;

namespace Ruedi.ViewModels;

/// <summary>
/// The size of the result list's rows, shared by all <see cref="ResultItem"/>s: changing it (the "Search result
/// size" setting) resizes every visible row at once.
/// </summary>
public sealed partial class ResultLayout : ObservableObject
{
    public ResultLayout(ResultSize size) => Apply(size);

    [ObservableProperty]
    public partial double RowHeight { get; private set; }

    [ObservableProperty]
    public partial double IconSize { get; private set; }

    [ObservableProperty]
    public partial double PlaceholderSize { get; private set; }

    public void Apply(ResultSize size)
    {
        var metrics = ResultMetrics.For(size);
        RowHeight = metrics.RowHeight;
        IconSize = metrics.IconSize;
        PlaceholderSize = metrics.PlaceholderSize;
    }
}
