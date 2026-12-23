using System.Windows;

namespace BatteryBar.UI;

/// <summary>Files dragged from Explorer.</summary>
internal static class ProfileDrop
{
    public static void Accept(DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    public static string[] Files(DragEventArgs e)
    {
        e.Handled = true;
        return e.Data.GetData(DataFormats.FileDrop) as string[] ?? [];
    }
}
