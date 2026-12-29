using System.ComponentModel;
using System.Drawing;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor.ViewModels;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.SigXor;

/// <summary>更新对话框（WinForms）：检查 → 下载（进度）→ 重启应用更新。</summary>
public sealed class UpdateWindow : Forms.Form
{
    /// <summary>当前打开的更新窗（截图前临时隐藏用）。</summary>
    public static UpdateWindow? Current { get; private set; }

    private readonly UpdateViewModel _vm;
    private readonly Forms.TableLayoutPanel _layout = new();
    private readonly Forms.Label _versionLine = new();
    private readonly Forms.Label _stateText = new();
    private readonly Forms.ProgressBar _progressBar = new();
    private readonly Forms.Label _notesHeader = new();
    private readonly Forms.TextBox _notesText = new();
    private readonly Forms.FlowLayoutPanel _buttonRow = new();
    private readonly Forms.Button _primaryButton = new();
    private readonly Forms.Button _secondaryButton = new();
    private float _scale = 1f;

    public UpdateWindow(UpdateViewModel vm)
    {
        _vm = vm;
        Current = this;

        AutoScaleMode = Forms.AutoScaleMode.None;
        FormBorderStyle = Forms.FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = Forms.FormStartPosition.Manual;
        Text = "更新";
        BackColor = SystemColors.Control;

        Rectangle primary = Forms.Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        double rawScale = CursorScreen.GetScaleForPoint(primary.X + primary.Width / 2, primary.Y + primary.Height / 2);
        _scale = (float)(rawScale > 0 ? rawScale : 1.0);

        BuildControls();
        _vm.PropertyChanged += OnVmPropertyChanged;
        Load += OnLoaded;
        FormClosed += OnClosedInternal;
        RefreshUi();
    }

    private void BuildControls()
    {
        float s = _scale;
        Font baseFont = new("Microsoft YaHei UI", 9f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        Font boldFont = new("Microsoft YaHei UI", 14f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        Font smallFont = new("Microsoft YaHei UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        Font notesFont = new("Microsoft YaHei UI", 12f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        Font buttonFont = new("Microsoft YaHei UI", 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        // 字体随窗体生命周期释放
        Font disposedBase = baseFont, disposedBold = boldFont, disposedSmall = smallFont,
            disposedNotes = notesFont, disposedButton = buttonFont;
        Disposed += (_, _) =>
        {
            disposedBase.Dispose();
            disposedBold.Dispose();
            disposedSmall.Dispose();
            disposedNotes.Dispose();
            disposedButton.Dispose();
        };

        _layout.Dock = Forms.DockStyle.Top;
        _layout.AutoSize = true;
        _layout.AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink;
        _layout.ColumnCount = 1;
        _layout.Padding = new Forms.Padding(
            CursorScreen.PhysicalSize(18, s), CursorScreen.PhysicalSize(14, s),
            CursorScreen.PhysicalSize(18, s), CursorScreen.PhysicalSize(14, s));
        _layout.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));

        _versionLine.AutoSize = true;
        _versionLine.Font = boldFont;
        _versionLine.Margin = new Forms.Padding(0, 0, 0, CursorScreen.PhysicalSize(10, s));

        _stateText.AutoSize = true;
        _stateText.Dock = Forms.DockStyle.Fill;
        _stateText.Font = baseFont;
        _stateText.Margin = new Forms.Padding(0, 0, 0, CursorScreen.PhysicalSize(8, s));

        _progressBar.Minimum = 0;
        _progressBar.Maximum = 100;
        _progressBar.Height = CursorScreen.PhysicalSize(16, s);
        _progressBar.Margin = new Forms.Padding(0, 0, 0, CursorScreen.PhysicalSize(8, s));
        _progressBar.Visible = false;

        _notesHeader.AutoSize = true;
        _notesHeader.Text = "更新内容：";
        _notesHeader.Font = smallFont;
        _notesHeader.Margin = new Forms.Padding(0, 0, 0, CursorScreen.PhysicalSize(4, s));
        _notesHeader.Visible = false;

        _notesText.Multiline = true;
        _notesText.ReadOnly = true;
        _notesText.ScrollBars = Forms.ScrollBars.Vertical;
        _notesText.Font = notesFont;
        _notesText.Height = CursorScreen.PhysicalSize(200, s);
        _notesText.Margin = new Forms.Padding(0, 0, 0, CursorScreen.PhysicalSize(10, s));
        _notesText.BackColor = SystemColors.Window;
        _notesText.Visible = false;

        _buttonRow.FlowDirection = Forms.FlowDirection.RightToLeft;
        _buttonRow.AutoSize = true;
        _buttonRow.AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink;
        _buttonRow.WrapContents = false;
        _buttonRow.Margin = new Forms.Padding(0);

        _secondaryButton.Text = "关闭";
        _secondaryButton.AutoSize = true;
        _secondaryButton.Font = buttonFont;
        _secondaryButton.Padding = new Forms.Padding(12, 2, 12, 2);
        _secondaryButton.Margin = new Forms.Padding(0, 0, CursorScreen.PhysicalSize(8, s), 0);
        _secondaryButton.Click += (_, _) => Close();

        _primaryButton.Text = "下载更新";
        _primaryButton.AutoSize = true;
        _primaryButton.Font = buttonFont;
        _primaryButton.Padding = new Forms.Padding(12, 2, 12, 2);
        _primaryButton.Visible = false;
        _primaryButton.Click += OnPrimaryClick;

        _buttonRow.Controls.Add(_secondaryButton);
        _buttonRow.Controls.Add(_primaryButton);

        _layout.Controls.Add(_versionLine, 0, 0);
        _layout.Controls.Add(_stateText, 0, 1);
        _layout.Controls.Add(_progressBar, 0, 2);
        _layout.Controls.Add(_notesHeader, 0, 3);
        _layout.Controls.Add(_notesText, 0, 4);
        _layout.Controls.Add(_buttonRow, 0, 5);

        Controls.Add(_layout);
    }

    private async void OnLoaded(object? sender, EventArgs e)
    {
        await _vm.CheckCommand.ExecuteAsync(null);
        RefreshUi();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        UiDispatcher.Post(() =>
        {
            if (!IsDisposed)
                RefreshUi();
        });
    }

    private void RefreshUi()
    {
        _versionLine.Text = $"当前版本 v{_vm.CurrentVersion}"
            + (_vm.NewVersion is null ? "" : $"  →  新版本 v{_vm.NewVersion}");

        _notesText.Visible = false;
        _notesHeader.Visible = false;
        _progressBar.Style = Forms.ProgressBarStyle.Continuous;
        _progressBar.Visible = false;
        _primaryButton.Visible = false;
        _secondaryButton.Text = "关闭";

        switch (_vm.State)
        {
            case UpdateFlowState.Checking:
                _stateText.Text = _vm.Message;
                _progressBar.Visible = true;
                _progressBar.Style = Forms.ProgressBarStyle.Marquee;
                break;
            case UpdateFlowState.UpToDate:
            case UpdateFlowState.Error:
                _stateText.Text = _vm.Message;
                _secondaryButton.Text = "确定";
                break;
            case UpdateFlowState.UpdateAvailable:
                _stateText.Text = _vm.Message;
                _notesHeader.Visible = true;
                _notesText.Visible = true;
                _notesText.Text = string.IsNullOrWhiteSpace(_vm.ReleaseNotes)
                    ? "（本次更新无发布说明）"
                    : _vm.ReleaseNotes;
                _primaryButton.Visible = true;
                _primaryButton.Text = "下载更新";
                _secondaryButton.Text = "稍后";
                break;
            case UpdateFlowState.Downloading:
                _stateText.Text = _vm.Message;
                _progressBar.Visible = true;
                _progressBar.Style = Forms.ProgressBarStyle.Continuous;
                _progressBar.Value = Math.Clamp((int)Math.Round(_vm.Progress), 0, 100);
                _secondaryButton.Text = "后台下载";
                break;
            case UpdateFlowState.ReadyToRestart:
                _stateText.Text = _vm.Message;
                _primaryButton.Visible = true;
                _primaryButton.Text = "立即重启";
                _secondaryButton.Text = "稍后";
                break;
        }

        AdjustSize();
    }

    private void AdjustSize()
    {
        _layout.PerformLayout();
        int width = CursorScreen.PhysicalSize(440, _scale);
        int height = Math.Max(
            CursorScreen.PhysicalSize(120, _scale),
            _layout.PreferredSize.Height);
        // FixedDialog 的 Size 含标题栏 / 边框，这里按 ClientSize 设定内容区大小。
        if (ClientSize.Width != width || ClientSize.Height != height)
        {
            ClientSize = new Size(width, height);
            if (!Visible)
                CursorScreen.CenterPhysical(this, Width, Height);
        }
    }

    private void OnPrimaryClick(object? sender, EventArgs e)
    {
        switch (_vm.State)
        {
            case UpdateFlowState.UpdateAvailable:
                _vm.DownloadCommand.Execute(null);
                RefreshUi();
                break;
            case UpdateFlowState.ReadyToRestart:
                Forms.DialogResult result = Forms.MessageBox.Show(
                    this,
                    "即将退出并重启应用以完成更新。\n未保存的编辑内容可能丢失，是否继续？",
                    "燧岚工具箱更新",
                    Forms.MessageBoxButtons.OKCancel,
                    Forms.MessageBoxIcon.Question);
                if (result != Forms.DialogResult.OK)
                    return;
                _vm.RestartCommand.Execute(null);
                break;
        }
    }

    private void OnClosedInternal(object? sender, Forms.FormClosedEventArgs e)
    {
        _vm.PropertyChanged -= OnVmPropertyChanged;
        if (ReferenceEquals(Current, this))
            Current = null;
    }
}
