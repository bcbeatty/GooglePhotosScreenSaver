using PhotoWallpaper.Core.Rotation;
using PhotoWallpaper.Core.Settings;

namespace PhotoWallpaper.Windows;

/// <summary>The "On this day" page: photos taken around today's date come up more often.</summary>
public sealed partial class SettingsEditorForm
{
    private readonly CheckBox _otdEnabled = new() { Text = "Show photos taken around today's date more often", AutoSize = true };
    private readonly NumericUpDown _otdBefore = new() { Minimum = 0, Maximum = OnThisDaySettings.MaximumDays, Width = 80 };
    private readonly NumericUpDown _otdAfter = new() { Minimum = 0, Maximum = OnThisDaySettings.MaximumDays, Width = 80 };
    private readonly NumericUpDown _otdPercent = new() { Minimum = 0, Maximum = 100, Increment = 5, Width = 80 };
    private readonly Label _otdWindow = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0), Tag = ThemeRole.Muted };

    private Control BuildOnThisDayPage()
    {
        var page = NewPage("On this day");
        var grid = NewGrid();
        AddRow(grid, "", _otdEnabled);
        AddRow(grid, "From:", Flow(_otdBefore, Hint("days before today's date")));
        AddRow(grid, "To:", Flow(_otdAfter, Hint("days after today's date")));
        AddRow(grid, "", _otdWindow);
        AddRow(grid, "Show them:", Flow(_otdPercent, Hint("% of the time")));
        AddRow(grid, "", Note(
            "A photo matches when its month and day fall in that range, in any year, this one included. The wallpaper " +
            "and the screen saver then pick that share of their photos from the matches, and the rest from the other " +
            "photos. With no matches, all photos are shown as usual."));
        AddRow(grid, "", Note(
            "The date is the one the camera recorded: the EXIF date for photos on your PC, and the date OneDrive " +
            "reports for OneDrive photos. Photos without one never match. The wallpaper app reads each photo's date " +
            "once, after a scan, so the first time it can take a few minutes before every photo is included. " +
            "Online-only files in a OneDrive-synced folder aren't read (that would download them); add that folder " +
            "on the OneDrive page to include them."));
        page.Controls.Add(grid);
        return page;
    }

    private void LoadOnThisDayValues(AppSettings s)
    {
        var otd = s.OnThisDay;
        _otdEnabled.Checked = otd.Enabled;
        _otdBefore.Value = otd.DaysBeforeClamped;
        _otdAfter.Value = otd.DaysAfterClamped;
        _otdPercent.Value = otd.PercentClamped;
    }

    private void ReadOnThisDayValues(AppSettings s)
    {
        s.OnThisDay.Enabled = _otdEnabled.Checked;
        s.OnThisDay.DaysBefore = (int)_otdBefore.Value;
        s.OnThisDay.DaysAfter = (int)_otdAfter.Value;
        s.OnThisDay.Percent = (int)_otdPercent.Value;
    }

    private void WireOnThisDayChangeTracking(EventHandler changed)
    {
        _otdEnabled.CheckedChanged += changed;
        _otdBefore.ValueChanged += changed;
        _otdAfter.ValueChanged += changed;
        _otdPercent.ValueChanged += changed;
    }

    private void UpdateOnThisDayState()
    {
        _otdBefore.Enabled = _otdAfter.Enabled = _otdPercent.Enabled = _otdEnabled.Checked;
        _otdWindow.Text = "Today that's " + OnThisDay.DescribeWindow(DateTime.Today, (int)_otdBefore.Value, (int)_otdAfter.Value) +
                          ", in any year.";
    }
}
