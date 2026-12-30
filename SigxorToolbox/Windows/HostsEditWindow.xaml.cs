using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SigxorToolbox.Core.LavaEnv.Models;
using SigxorToolbox.Core.LavaEnv.Services;
using SigxorToolbox.Core.Services;
using SigxorToolbox.Host.Infrastructure;

namespace SigxorToolbox.Host.Windows;

/// <summary>
/// 管理员态下编辑 Hosts（由 --edit-hosts 启动，绕过单实例）。
/// WPF 窗口（UI-14），顶部工具栏 + 编辑区 + 校验状态栏。
/// </summary>
public partial class HostsEditWindow : Window
{
    private static readonly string HostsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers", "etc", "hosts");

    private string _savedText = string.Empty;
    private HostsValidationResult _validation = HostsFileValidator.Validate(string.Empty);

    public HostsEditWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        PreviewKeyDown += OnWindowKeyDown;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => ReloadFromDisk();

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SaveHosts();
            e.Handled = true;
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveHosts();

    private void OnReloadClick(object sender, RoutedEventArgs e) => ReloadWithConfirm();

    private void OnOpenNotepadClick(object sender, RoutedEventArgs e) => OpenInNotepad();

    private void OnLocateFileClick(object sender, RoutedEventArgs e)
        => HostServices.OpenFolder(UtilityService.HostsPath);

    private void OnOpenEnvironmentClick(object sender, RoutedEventArgs e) => OpenEnvironmentVariables();

    private void OnIssuesClick(object sender, RoutedEventArgs e) => ShowIssues();

    private void OnEditorTextChanged(object sender, TextChangedEventArgs e) => ValidateAndRender();

    private void ReloadFromDisk()
    {
        try
        {
            _savedText = File.Exists(HostsPath) ? File.ReadAllText(HostsPath, Encoding.UTF8) : "";
            Editor.Text = _savedText;
            SetStatus("可写（管理员）", "StatusSuccessBrush");
            ValidateAndRender();
        }
        catch (Exception ex)
        {
            _savedText = string.Empty;
            SetStatus($"读取失败：{ex.Message}", "DangerBrush");
        }
    }

    private void ReloadWithConfirm()
    {
        if (!string.Equals(Editor.Text, _savedText, StringComparison.Ordinal))
        {
            MessageBoxResult result = MessageBox.Show(
                this,
                "重新加载会丢弃尚未保存的修改，是否继续？",
                "重新加载 Hosts",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);
            if (result != MessageBoxResult.OK)
                return;
        }

        ReloadFromDisk();
        SetStatus("已重新加载", "StatusSuccessBrush");
    }

    private void SaveHosts()
    {
        try
        {
            File.WriteAllText(HostsPath, Editor.Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _savedText = Editor.Text;
            SetStatus("已保存", "StatusSuccessBrush");
        }
        catch (Exception ex)
        {
            SetStatus($"保存失败：{ex.Message}", "DangerBrush");
        }
    }

    private void ValidateAndRender()
    {
        _validation = HostsFileValidator.Validate(Editor.Text);
        var issues = _validation.Issues;
        bool hasIssues = issues.Count > 0;
        IssuesButton.Visibility = hasIssues ? Visibility.Visible : Visibility.Collapsed;
        IssuesButton.Content = hasIssues ? $"查看问题 ({issues.Count})" : "";

        string text = Editor.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            CountText.Text = "";
            SetStatus("空文件", "TextSecondaryBrush");
            return;
        }

        CountText.Text = _validation.EntryCount > 0
            ? $"{_validation.EntryCount} 条有效记录"
            : "无有效记录";

        if (_validation.HasErrors)
        {
            string message = _validation.WarningCount > 0
                ? $"✕ {_validation.ErrorCount} 个错误 · {_validation.WarningCount} 个警告"
                : $"✕ {_validation.ErrorCount} 个错误";
            SetStatus(message, "DangerBrush");
        }
        else if (_validation.WarningCount > 0)
        {
            SetStatus($"⚠ {_validation.WarningCount} 个警告", "StatusWarningBrush");
        }
        else
        {
            SetStatus("✓ 格式正常", "StatusSuccessBrush");
        }
    }

    private void SetStatus(string message, string brushKey)
    {
        StatusText.Text = message;
        StatusText.Foreground = (Brush)FindResource(brushKey);
    }

    private void ShowIssues()
    {
        var builder = new StringBuilder();
        foreach (HostsValidationIssue issue in _validation.Issues)
        {
            string tag = issue.IsError ? "错误" : "警告";
            builder.AppendLine($"{issue.LineLabel} [{tag}] {issue.Message}");
        }

        if (builder.Length == 0)
            builder.Append("没有问题");

        MessageBox.Show(
            this,
            builder.ToString(),
            "Hosts 校验问题",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void OpenInNotepad()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "notepad.exe",
                Arguments = $"\"{UtilityService.HostsPath}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this, ex.Message, "无法打开记事本",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenEnvironmentVariables()
    {
        try
        {
            SystemTools.OpenEnvironmentVariables();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this, ex.Message, "无法打开环境变量",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
