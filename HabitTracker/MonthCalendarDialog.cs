using System.Globalization;
using _Microsoft.Android.Resource.Designer;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using HabitTracker.Core;
using HabitTracker.Data;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Color = Android.Graphics.Color;

namespace HabitTracker;

// A month overview, GitHub-contribution style: each day is shaded by the share of
// tracked habits completed. Tapping a day jumps the tracker there.
public class MonthCalendarDialog
{
    private readonly Context _context;
    private readonly Database _database;
    private readonly DateTime _selected;
    private readonly CultureInfo _culture;
    private readonly Action<DateTime> _onPicked;
    private readonly LinearLayout _root;
    private readonly TextView _title;
    private readonly LinearLayout _grid;
    private AlertDialog? _dialog;
    private int _year;
    private int _month;
    private int _loadVersion;

    private MonthCalendarDialog(Context context, Database database, DateTime selected, CultureInfo culture,
        Action<DateTime> onPicked)
    {
        _context = context;
        _database = database;
        _selected = selected.Date;
        _culture = culture;
        _onPicked = onPicked;
        _year = selected.Year;
        _month = selected.Month;

        _root = new LinearLayout(context) { Orientation = Orientation.Vertical };
        _root.SetPadding(Dp(16), Dp(16), Dp(16), Dp(8));

        var header = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        header.SetGravity(GravityFlags.CenterVertical);
        header.AddView(NavButton("‹", ResourceConstant.String.previous_month, -1));
        _title = new TextView(context)
        {
            TextSize = 18,
            Gravity = GravityFlags.Center,
            LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f)
        };
        _title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        _title.SetTextColor(Res(ResourceConstant.Color.textColorPrimary));
        header.AddView(_title);
        header.AddView(NavButton("›", ResourceConstant.String.next_month, 1));
        _root.AddView(header);

        var weekdays = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        weekdays.SetPadding(0, Dp(12), 0, Dp(4));
        foreach (var day in HabitSchedule.MondayFirst)
        {
            var label = new TextView(context)
            {
                Text = culture.DateTimeFormat.AbbreviatedDayNames[(int)day].TrimEnd('.').ToUpper(culture),
                TextSize = 10,
                Gravity = GravityFlags.Center,
                LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f),
                ImportantForAccessibility = ImportantForAccessibility.No
            };
            label.SetTextColor(Res(ResourceConstant.Color.textColorSecondary));
            weekdays.AddView(label);
        }
        _root.AddView(weekdays);

        _grid = new LinearLayout(context) { Orientation = Orientation.Vertical };
        _root.AddView(_grid);
        _root.AddView(BuildLegend());
    }

    public static async Task ShowAsync(Context context, Database database, DateTime selected, CultureInfo culture,
        Action<DateTime> onPicked)
    {
        var calendar = new MonthCalendarDialog(context, database, selected, culture, onPicked);
        var builder = new AlertDialog.Builder(context);
        builder.SetView(calendar._root);
        builder.SetNegativeButton(context.GetString(ResourceConstant.String.cancel), (_, _) => { });
        calendar._dialog = builder.Create();
        calendar._dialog.Show();
        await calendar.RenderAsync();
    }

    private Button NavButton(string glyph, int descriptionRes, int delta)
    {
        var button = new Button(_context, null, Android.Resource.Attribute.BorderlessButtonStyle)
        {
            Text = glyph,
            TextSize = 22,
            ContentDescription = _context.GetString(descriptionRes),
            LayoutParameters = new LinearLayout.LayoutParams(Dp(48), Dp(48))
        };
        button.SetTextColor(Res(ResourceConstant.Color.colorPrimary));
        button.Click += (_, _) =>
        {
            var first = new DateTime(_year, _month, 1).AddMonths(delta);
            _year = first.Year;
            _month = first.Month;
            UiSafe.Run(_context, RenderAsync);
        };
        return button;
    }

    private async Task RenderAsync()
    {
        var version = ++_loadVersion;
        var year = _year;
        var month = _month;
        _title.Text = _culture.TextInfo.ToTitleCase(new DateTime(year, month, 1).ToString("MMMM yyyy", _culture));

        var gridStart = DateMath.MonthGridStart(year, month);
        var weeks = DateMath.MonthGridWeeks(year, month);
        var completions = await _database.GetHabitCompletionsInRangeAsync(gridStart, gridStart.AddDays(weeks * 7));
        var habitIds = (await _database.GetAllHabitsAsync()).Select(h => h.Id).ToHashSet();
        var summary = DateMath.SummarizeByDay(completions, habitIds);
        if (version != _loadVersion) return; // the user already flipped to another month

        _grid.RemoveAllViews();
        for (var week = 0; week < weeks; week++)
        {
            var row = new LinearLayout(_context) { Orientation = Orientation.Horizontal };
            for (var d = 0; d < 7; d++)
                row.AddView(BuildCell(gridStart.AddDays(week * 7 + d), month, summary));
            _grid.AddView(row);
        }
    }

    private View BuildCell(DateTime date, int month, Dictionary<DateTime, (int Tracked, int Completed)> summary)
    {
        var inMonth = date.Month == month;
        var (tracked, completed) = summary.GetValueOrDefault(date);
        var level = Level(tracked, completed);

        var cell = new TextView(_context)
        {
            Text = date.Day.ToString(),
            TextSize = 13,
            Gravity = GravityFlags.Center,
            LayoutParameters = new LinearLayout.LayoutParams(0, Dp(40), 1f)
            {
                LeftMargin = Dp(2), RightMargin = Dp(2), TopMargin = Dp(2), BottomMargin = Dp(2)
            },
            Alpha = inMonth ? 1f : 0.35f
        };

        var background = new GradientDrawable();
        background.SetCornerRadius(Dp(8));
        background.SetColor(LevelColor(level));
        if (date == _selected)
            background.SetStroke(Dp(2), Res(ResourceConstant.Color.textColorPrimary));
        cell.Background = background;

        cell.SetTextColor(level >= 3 ? Color.White
            : date == DateTime.Today ? Res(ResourceConstant.Color.colorPrimary)
            : Res(ResourceConstant.Color.textColorPrimary));
        if (date == DateTime.Today) cell.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);

        cell.ContentDescription = date.ToString("MMMM d", _culture) + ", " + (tracked == 0
            ? _context.GetString(ResourceConstant.String.a11y_nothing_tracked)
            : string.Format(_context.GetString(ResourceConstant.String.widget_progress), completed, tracked));
        cell.Clickable = true;
        cell.Click += (_, _) =>
        {
            _dialog?.Dismiss();
            _onPicked(date);
        };
        return cell;
    }

    // 0 = nothing tracked, 1 = tracked but none done, 2 = under half, 3 = half or more, 4 = all done
    private static int Level(int tracked, int completed)
    {
        if (tracked == 0) return 0;
        if (completed == 0) return 1;
        if (completed == tracked) return 4;
        return completed * 2 >= tracked ? 3 : 2;
    }

    private Color LevelColor(int level)
    {
        var primary = Res(ResourceConstant.Color.colorPrimary);
        return level switch
        {
            0 => Color.Transparent,
            1 => WithAlpha(Res(ResourceConstant.Color.textColorSecondary), 0.18f),
            2 => WithAlpha(primary, 0.35f),
            3 => WithAlpha(primary, 0.7f),
            _ => primary
        };
    }

    private View BuildLegend()
    {
        var legend = new LinearLayout(_context)
        {
            Orientation = Orientation.Horizontal,
            ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants
        };
        legend.SetGravity(GravityFlags.CenterVertical | GravityFlags.End);
        legend.SetPadding(0, Dp(10), 0, 0);
        legend.AddView(LegendLabel(ResourceConstant.String.legend_less));
        for (var level = 1; level <= 4; level++)
        {
            var swatch = new View(_context)
            {
                LayoutParameters = new LinearLayout.LayoutParams(Dp(12), Dp(12)) { LeftMargin = Dp(3), RightMargin = Dp(3) }
            };
            var shape = new GradientDrawable();
            shape.SetCornerRadius(Dp(3));
            shape.SetColor(LevelColor(level));
            swatch.Background = shape;
            legend.AddView(swatch);
        }
        legend.AddView(LegendLabel(ResourceConstant.String.legend_more));
        return legend;
    }

    private TextView LegendLabel(int textRes)
    {
        var label = new TextView(_context) { Text = _context.GetString(textRes), TextSize = 11 };
        label.SetTextColor(Res(ResourceConstant.Color.textColorSecondary));
        return label;
    }

    private static Color WithAlpha(Color color, float alpha) =>
        Color.Argb((int)(alpha * 255), color.R, color.G, color.B);

    private Color Res(int id) => new(AndroidX.Core.Content.ContextCompat.GetColor(_context, id));

    private int Dp(float value) =>
        (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, value, _context.Resources!.DisplayMetrics);
}
