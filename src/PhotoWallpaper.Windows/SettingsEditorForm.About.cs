using System.Reflection;
using PhotoWallpaper.Core;

namespace PhotoWallpaper.Windows;

/// <summary>The "About" page: which app this is, its version and when it was built.</summary>
public sealed partial class SettingsEditorForm
{
    private Control BuildAboutPage()
    {
        var page = NewPage("About");
        var grid = NewGrid();
        var info = BuildInfo.Current;
        var entry = Assembly.GetEntryAssembly();
        var app = entry?.GetCustomAttribute<AssemblyTitleAttribute>()?.Title ?? entry?.GetName().Name ?? "Photo Wallpaper";

        AddRow(grid, "App:", Value(app));
        AddRow(grid, "Version:", Value(info.Version));
        AddRow(grid, "Built:", Value(info.BuiltText()));
        if (info.Commit != null) AddRow(grid, "Commit:", Value(info.Commit));
        AddRow(grid, "", Note(
            "The wallpaper app, the screen saver and the settings app share one version number. Each shows its own " +
            "build date, so an app that wasn't updated with the others stands out here."));
        page.Controls.Add(grid);
        return page;
    }

    /// <summary>A value people may want to copy, such as the version: selectable, but not editable.</summary>
    private static TextBox Value(string text) => new()
    {
        Text = text,
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        Width = 360,
        TabStop = false,
    };
}
