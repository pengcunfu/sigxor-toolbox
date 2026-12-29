using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using DevEnv.Core.LavaEnv.Models;
using DevEnv.Core.LavaEnv.Services;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.Windows;

/// <summary>管理员态下编辑 Hosts（由 --edit-hosts 启动，绕过单实例）。WinForms 窗体，替代原 WPF HostsEditWindow。</summary>
public sealed class HostsEditForm : Forms.Form
{
    private static readonly string HostsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers", "etc", "hosts");

    private readonly Forms.TextBox _editor = new();
    private readonly Forms.ToolStrip _toolbar = new();
    private readonly Forms.StatusStrip _statusStrip = new();
    private readonly Forms.ToolStripStatusLabel _statusLabel = new();
    private readonly Forms.ToolStripStatusLabel _countLabel = new();
    private readonly Forms.ToolStripStatusLabel _issuesLabel = new();

    private string _savedText = string.Empty;
    private HostsValidationResult _validation = HostsFileValidator.Validate(string.Empty);
    private readonly float _scale;

    public HostsEditForm()
    {
        AutoScaleMode = Forms.AutoScaleMode.None;
        Text = "Hosts 文件编辑器（管理员）";
        StartPosition = Forms.FormStartPosition.Manual;
        FormBorderStyle = Forms.FormBorderStyle.Sizable;
        KeyPreview = true;
        BackColor = Color.White;

        Rectangle primary = Forms.Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        double rawScale = CursorScreen.GetScaleForPoint(primary.X + primary.Width / 2, primary.Y + primary.Height / 2);
        _scale = (float)(rawScale > 0 ? rawScale : 1.0);

        BuildToolbar();
        BuildEditor();
        BuildStatusStrip();

        Controls.Add(_editor);
        Controls.Add(_toolbar);
        Controls.Add(_statusStrip);
        _editor.BringToFront();

        CursorScreen.Center(this);
        MinimumSize = new Size(
            CursorScreen.PhysicalSize(800, _scale),
            CursorScreen.PhysicalSize(560, _scale));

        Load += (_, _) => ReloadFromDisk();
        KeyDown += OnFormKeyDown;
    }

    private void BuildToolbar()
    {
        _toolbar.GripStyle = Forms.ToolStripGripStyle.Hidden;
        _toolbar.RenderMode = Forms.ToolStripRenderMode.System;
        _toolbar.Padding = new Forms.Padding(4);

        var saveButton = new Forms.ToolStripButton("保存")
        {
            Font = new Font("Microsoft YaHei UI", 12f * _scale, FontStyle.Bold, GraphicsUnit.Pixel),
            DisplayStyle = Forms.ToolStripItemDisplayStyle.Text,
            Padding = new Forms.Padding(8, 2, 8, 2),
            ToolTipText = "保存 Hosts 文件（Ctrl+S）",
        };
        saveButton.Click += (_, _) => SaveHosts();

        _toolbar.Items.Add(saveButton);
        _toolbar.Items.Add(new Forms.ToolStripSeparator());
        _toolbar.Items.Add(CreateToolButton("重新加载", () => ReloadWithConfirm()));
        _toolbar.Items.Add(CreateToolButton("在记事本中打开", OpenInNotepad));
        _toolbar.Items.Add(CreateToolButton("定位到文件", () => HostServices.OpenFolder(UtilityService.HostsPath)));
        _toolbar.Items.Add(new Forms.ToolStripSeparator());
        _toolbar.Items.Add(CreateToolButton("环境变量", OpenEnvironmentVariables));
    }

    private Forms.ToolStripButton CreateToolButton(string text, Action action)
    {
        var button = new Forms.ToolStripButton(text)
        {
            Font = new Font("Microsoft YaHei UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel),
            DisplayStyle = Forms.ToolStripItemDisplayStyle.Text,
            Padding = new Forms.Padding(8, 2, 8, 2),
        };
        button.Click += (_, _) => action();
        return button;
    }

    private void BuildEditor()
    {
        _editor.Multiline = true;
        _editor.AcceptsReturn = true;
        _editor.AcceptsTab = true;
        _editor.WordWrap = false;
        _editor.ScrollBars = Forms.ScrollBars.Both;
        _editor.Dock = Forms.DockStyle.Fill;
        _editor.Font = new Font("Consolas", 10.5f * 96f / 72f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _editor.BackColor = Color.White;
        _editor.ForeColor = Color.FromArgb(0x15, 0x1A, 0x24);
        _editor.BorderStyle = Forms.BorderStyle.FixedSingle;
        _editor.TextChanged += (_, _) => ValidateAndRender();
    }

    private void BuildStatusStrip()
    {
        _statusStrip.SizingGrip = false;
        _statusStrip.BackColor = Color.FromArgb(0xF7, 0xF8, 0xFA);
        _statusLabel.Spring = true;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _countLabel.TextAlign = ContentAlignment.MiddleRight;
        _issuesLabel.IsLink = true;
        _issuesLabel.LinkBehavior = Forms.LinkBehavior.HoverUnderline;
        _issuesLabel.LinkColor = Color.FromArgb(0x25, 0x63, 0xEB);
        _issuesLabel.Click += (_, _) => ShowIssues();
        _issuesLabel.Visible = false;

        _statusStrip.Items.Add(_statusLabel);
        _statusStrip.Items.Add(_countLabel);
        _statusStrip.Items.Add(_issuesLabel);
    }

    private void ReloadFromDisk()
    {
        try
        {
            _savedText = File.Exists(HostsPath) ? File.ReadAllText(HostsPath, Encoding.UTF8) : "";
            _editor.Text = _savedText;
            SetStatus("可写（管理员）", Color.FromArgb(0x2F, 0x6B, 0x4F));
            ValidateAndRender();
        }
        catch (Exception ex)
        {
            _savedText = string.Empty;
            SetStatus($"读取失败：{ex.Message}", Color.FromArgb(0xC0, 0x39, 0x2B));
        }
    }

    private void ReloadWithConfirm()
    {
        if (!string.Equals(_editor.Text, _savedText, StringComparison.Ordinal))
        {
            Forms.DialogResult result = Forms.MessageBox.Show(
                this,
                "重新加载会丢弃尚未保存的修改，是否继续？",
                "重新加载 Hosts",
                Forms.MessageBoxButtons.OKCancel,
                Forms.MessageBoxIcon.Question);
            if (result != Forms.DialogResult.OK)
                return;
        }

        ReloadFromDisk();
        SetStatus("已重新加载", Color.FromArgb(0x2F, 0x6B, 0x4F));
    }

    private void SaveHosts()
    {
        try
        {
            File.WriteAllText(HostsPath, _editor.Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _savedText = _editor.Text;
            SetStatus("已保存", Color.FromArgb(0x2F, 0x6B, 0x4F));
        }
        catch (Exception ex)
        {
            SetStatus($"保存失败：{ex.Message}", Color.FromArgb(0xC0, 0x39, 0x2B));
        }
    }

    private void ValidateAndRender()
    {
        _validation = HostsFileValidator.Validate(_editor.Text);
        var issues = _validation.Issues;
        bool hasIssues = issues.Count > 0;
        _issuesLabel.Visible = hasIssues;
        _issuesLabel.Text = hasIssues ? $"查看问题 ({issues.Count})" : "";

        string text = _editor.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            _countLabel.Text = "";
            SetStatus("空文件", Color.FromArgb(0x6B, 0x72, 0x80));
            return;
        }

        _countLabel.Text = _validation.EntryCount > 0
            ? $"{_validation.EntryCount} 条有效记录"
            : "无有效记录";

        if (_validation.HasErrors)
        {
            string message = _validation.WarningCount > 0
                ? $"✕ {_validation.ErrorCount} 个错误 · {_validation.WarningCount} 个警告"
                : $"✕ {_validation.ErrorCount} 个错误";
            SetStatus(message, Color.FromArgb(0xC0, 0x39, 0x2B));
        }
        else if (_validation.WarningCount > 0)
        {
            SetStatus($"⚠ {_validation.WarningCount} 个警告", Color.FromArgb(0xB7, 0x79, 0x1F));
        }
        else
        {
            SetStatus("✓ 格式正常", Color.FromArgb(0x2F, 0x6B, 0x4F));
        }
    }

    private void SetStatus(string message, Color color)
    {
        _statusLabel.Text = message;
        _statusLabel.ForeColor = color;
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

        Forms.MessageBox.Show(
            this,
            builder.ToString(),
            "Hosts 校验问题",
            Forms.MessageBoxButtons.OK,
            Forms.MessageBoxIcon.Information);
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
            Forms.MessageBox.Show(
                this, ex.Message, "无法打开记事本",
                Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning);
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
            Forms.MessageBox.Show(
                this, ex.Message, "无法打开环境变量",
                Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning);
        }
    }

    private void OnFormKeyDown(object? sender, Forms.KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Forms.Keys.S)
        {
            SaveHosts();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }
}
