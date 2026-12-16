using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using WinFlow.Core.Models;

namespace WinFlow.Views;

public partial class MainWindow
{
    private int _weeksBack;
    private string _report = "";
    private string T(string en, string zh) => _appState.Settings.ChineseInterface ? zh : en;

    private void EarlierWeek_Click(object sender, RoutedEventArgs e) { _weeksBack++; RefreshInsights(); }
    private void LaterWeek_Click(object sender, RoutedEventArgs e) { _weeksBack--; RefreshInsights(); }
    private void LatestWeek_Click(object sender, RoutedEventArgs e) { _weeksBack = 0; RefreshInsights(); }

    private void ReportSettings_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("Settings");
        OpenSettingsCategory("Writing");
    }

    private void CopyReport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(_report);
            CopyReport.Content = T("Copied", "已复制");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            CopyReport.Content = T("Clipboard busy", "剪贴板忙");
        }
    }

    private void RefreshInsights()
    {
        var settings = _appState.Settings;
        var days = _appState.HistoryStore?.GetDailyUsage() ?? Array.Empty<DailyUsage>();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var oldest = days.Count == 0 ? today : days.Min(d => d.Key.Day);
        var maxBack = Math.Clamp((today.DayNumber - oldest.DayNumber) / 7, 0, 52);
        _weeksBack = Math.Clamp(_weeksBack, 0, maxBack);
        var end = today.AddDays(-7 * _weeksBack);
        var report = new UsageReport(days, end.AddDays(-6), end, settings.Prices);
        EarlierWeek.IsEnabled = _weeksBack < maxBack;
        LatestWeek.IsEnabled = LaterWeek.IsEnabled = _weeksBack > 0;
        CopyReport.IsEnabled = report.Attempts > 0;
        CopyReport.Content = T("Copy report", "复制周报");
        ReportScope.Text = !settings.Writing.SaveUsage
            ? T("App usage is off. Enable it in App writing to include new dictations.", "应用统计已关闭。在“应用写作”中开启后可统计新听写。")
            : settings.KeepDailyReports ? T("Local daily totals · up to 365 days", "本地每日汇总 · 最长保留 365 天")
            : T("Based on retained History · up to 200 entries from the past year", "基于过去一年内保留的历史记录 · 最多 200 条");
        ReportDates.Text = $"{report.Start:yyyy-MM-dd}  –  {end:yyyy-MM-dd}";
        ReportWords.Text = report.Words.ToString("N0");
        ReportMinutes.Text = report.Minutes.ToString("N1");
        ReportSuccess.Text = report.Attempts == 0 ? "—" : ((double)report.Completed / report.Attempts).ToString("P0");
        var counts = Enumerable.Range(0,7).Select(i => report.Rows.Where(r => r.Key.Day == report.Start.AddDays(i)).Sum(r => r.Words)).ToArray();
        var max = Math.Max(1, counts.Max());
        WeekChart.Children.Clear();
        var culture = CultureInfo.GetCultureInfo(T("en-US", "zh-CN"));
        for (int i = 0; i < counts.Length; i++)
        {
            var date = report.Start.AddDays(i);
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Height = 134, ToolTip = $"{date:yyyy-MM-dd} · {counts[i]:N0}" };
            var height = counts[i] == 0 ? 2 : Math.Max(5, 82d * counts[i] / max);
            column.Children.Add(new TextBlock { Text = counts[i].ToString("N0"), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Margin = new Thickness(0,82-height,0,4) });
            var bar = new Border { Height = height, CornerRadius = new CornerRadius(4), Width = 34, Opacity = counts[i] == 0 ? 0.25 : 0.88 };
            bar.SetResourceReference(BackgroundProperty, "FlowAccentBrush");
            column.Children.Add(bar);
            column.Children.Add(new TextBlock { Text = date.ToString("ddd", culture), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, Margin = new Thickness(0,6,0,0) });
            WeekChart.Children.Add(column);
        }
        ReportDetail.Text = report.Attempts == 0 ? T("No recorded usage this week.", "本周没有统计数据。") :
            T($"{report.Completed} of {report.Attempts} completed · {report.AverageLatency:0.0} s average processing",
              $"成功 {report.Completed} / {report.Attempts} 次 · 平均处理 {report.AverageLatency:0.0} 秒");
        var apps = report.Rows.GroupBy(r => r.Key.App).OrderByDescending(g => g.Sum(r => r.Words));
        ReportApps.Text = report.Attempts == 0 ? "—" : string.Join(Environment.NewLine, apps.Select(g =>
            $"{g.Key}    ·    {g.Sum(r => r.Words):N0} {T("words", "字词")}    ·    {g.Sum(r => r.Attempts)} {T("attempts", "次")}"));
        ReportStyles.Text = string.Join("    ·    ", report.Rows.GroupBy(r => r.Key.Mode).Select(g => $"{UiStrings.Mode(g.Key)}  {g.Sum(r => r.Attempts)}"));
        ReportModels.Text = string.Join(Environment.NewLine, report.Rows.Where(r => r.Key.Model != null)
            .GroupBy(r => (r.Key.Model, r.Key.Local)).Select(g =>
                $"{g.Key.Model}  ·  {(g.Key.Local == true ? T("Local", "本地") : g.Key.Local == false ? T("Cloud", "云端") : "—")}  ·  {T("Tokens in / out", "输入 / 输出 Token")}  {g.Sum(r => r.InputTokens):N0} / {g.Sum(r => r.OutputTokens):N0}" +
                (g.Any(r => r.MissingTokens > 0) ? T(" (incomplete)", "（不完整）") : "")));
        ReportPrice.Text = report.EstimatedUsd is decimal cost
            ? $"{T("Estimated API cost","预估 API 费用")}  USD {cost:0.0000}" + (report.Partial ? T(" (partial)", "（部分估算）") : "")
            : T("Cost unavailable · check rates and usage data", "无法估算费用 · 请检查单价和用量数据");
        _report = string.Join(Environment.NewLine, T("WinFlow weekly report", "WinFlow 听写周报"), ReportDates.Text,
            ReportScope.Text, $"{ReportWords.Text} {T("words", "字词")} · {ReportMinutes.Text} {T("minutes", "分钟")} · {ReportSuccess.Text} {T("success", "成功率")}",
            ReportDetail.Text, ReportApps.Text, ReportStyles.Text, ReportPrice.Text, ReportModels.Text);
    }
}
