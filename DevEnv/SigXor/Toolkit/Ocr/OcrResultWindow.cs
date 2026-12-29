using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using DevEnv.Core.SigXor.Toolkit;
using DevEnv.Host.SigXor.Services;
using DevEnv.Host.SigXor.Toolkit.Capture;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.SigXor.Toolkit.Ocr;

/// <summary>OCR 识别结果浮窗（WinForms 窗体，脚本化排版与自绘标题栏）。</summary>
public sealed class OcrResultWindow : Forms.Form
{
    private readonly ScreenService _screenService;
    private readonly Forms.Panel _header = new();
    private readonly Forms.TextBox _result = new();
    private readonly Forms.Label _meta = new();
    private readonly Forms.Button _copy = new();
    private readonly Forms.Button _close = new();

    private PixelRect _anchor;
    private bool _hasAnchor;
    private float _scale = 1f;
    private string _statusText = "正在准备...";
    private bool _statusSuccess;

    private Font? _titleFont;
    private Font? _statusFont;
    private Font? _resultFont;
    private Font? _metaFont;
    private Font? _buttonFont;
    private Font? _closeFont;

    public OcrResultWindow(ScreenService screens)
    {
        _screenService = screens;

        AutoScaleMode = Forms.AutoScaleMode.None;
        FormBorderStyle = Forms.FormBorderStyle.None;
        StartPosition = Forms.FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Color.White;
        Text = "OCR 识别结果";
        DoubleBuffered = true;
        SetStyle(
            Forms.ControlStyles.OptimizedDoubleBuffer
            | Forms.ControlStyles.AllPaintingInWmPaint
            | Forms.ControlStyles.UserPaint
            | Forms.ControlStyles.ResizeRedraw,
            true);

        _header.MouseDown += OnHeaderMouseDown;
        _header.Paint += OnHeaderPaint;

        _result.Multiline = true;
        _result.ReadOnly = true;
        _result.ScrollBars = Forms.ScrollBars.Vertical;
        _result.BackColor = Color.FromArgb(0xF4, 0xF6, 0xF8);
        _result.ForeColor = Color.FromArgb(0x15, 0x1A, 0x24);
        _result.BorderStyle = Forms.BorderStyle.FixedSingle;

        _meta.BackColor = Color.Transparent;
        _meta.ForeColor = Color.FromArgb(0x8A, 0x93, 0xA3);
        _meta.TextAlign = ContentAlignment.MiddleLeft;

        _copy.Text = "复制文本";
        _copy.FlatStyle = Forms.FlatStyle.Flat;
        _copy.FlatAppearance.BorderSize = 0;
        _copy.BackColor = Color.FromArgb(0x2A, 0x5B, 0x8A);
        _copy.ForeColor = Color.White;
        _copy.Cursor = Forms.Cursors.Hand;
        _copy.Enabled = false;
        _copy.Click += (_, _) => OnCopyClick();

        _close.Text = "×";
        _close.FlatStyle = Forms.FlatStyle.Flat;
        _close.FlatAppearance.BorderSize = 0;
        _close.FlatAppearance.MouseOverBackColor = Color.FromArgb(0xF0, 0xF2, 0xF5);
        _close.FlatAppearance.MouseDownBackColor = Color.FromArgb(0xE3, 0xE7, 0xEE);
        _close.BackColor = Color.FromArgb(0xFA, 0xFB, 0xFC);
        _close.ForeColor = Color.FromArgb(0x5B, 0x65, 0x77);
        _close.Cursor = Forms.Cursors.Hand;
        _close.TabStop = false;
        _close.Click += (_, _) => Close();

        Controls.Add(_header);
        Controls.Add(_result);
        Controls.Add(_meta);
        Controls.Add(_copy);
        Controls.Add(_close);
        _close.BringToFront();
    }

    public void ShowBusy(string message, PixelRect anchor)
    {
        _anchor = anchor;
        _hasAnchor = true;
        _copy.Enabled = false;
        _result.Text = "";
        _meta.Text = "";
        SetStatus(message, success: false);
        double rawScale = ComputeScale();
        _scale = (float)(rawScale > 0 ? rawScale : 1.0);
        var size = new Size((int)Math.Round(600 * _scale), (int)Math.Round(380 * _scale));
        ApplyLayout(_scale, size);
        Bounds = new Rectangle(0, 0, size.Width, size.Height);
        Show();
        Reposition();
        WindowPlacement.ForceForeground(Handle);
        Activate();
        Focus();
    }

    public void SetBusy(string message) => SetStatus(message, success: false);

    /// <summary>截图预览被拖动时，结果窗跟随新的选区位置。</summary>
    public void MoveTo(PixelRect anchor)
    {
        _anchor = anchor;
        _hasAnchor = true;
        Reposition();
    }

    public void ShowResult(string text)
    {
        string content = text ?? "";
        SetStatus("识别完成", success: true);
        _result.Text = content;
        _copy.Enabled = !string.IsNullOrWhiteSpace(content);
        _meta.Text = BuildMeta(content);
        Reposition();
    }

    public void ShowFailure(string message)
    {
        SetStatus(message, success: false);
        _copy.Enabled = false;
        _meta.Text = "";
        Reposition();
    }

    private void SetStatus(string message, bool success)
    {
        _statusText = message ?? "";
        _statusSuccess = success;
        _header.Invalidate();
    }

    private static string BuildMeta(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        int lines = normalized.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        int chars = normalized.Replace("\n", "").Length;
        return $"{chars} 字 · {lines} 行";
    }

    private double ComputeScale()
    {
        if (_hasAnchor && _anchor.Width > 0)
            return _screenService.GetScaleForPoint(
                _anchor.X + _anchor.Width / 2, _anchor.Y + _anchor.Height / 2);
        Rectangle area = Forms.Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return _screenService.GetScaleForPoint(area.X + area.Width / 2, area.Y + area.Height / 2);
    }

    private void Reposition()
    {
        double rawScale = ComputeScale();
        float s = (float)(rawScale > 0 ? rawScale : 1.0);
        var size = new Size((int)Math.Round(600 * s), (int)Math.Round(380 * s));
        if (Math.Abs(s - _scale) > 0.001f || ClientSize != size)
        {
            _scale = s;
            ApplyLayout(s, size);
        }

        Forms.Screen? screen = _hasAnchor
            ? _screenService.GetScreenForRect(_anchor)
            : Forms.Screen.PrimaryScreen;
        PixelRect area = screen is null
            ? new PixelRect(0, 0, 1920, 1080)
            : _screenService.GetWorkingArea(screen);

        int margin = (int)Math.Round(8 * s);
        int x = _hasAnchor
            ? _anchor.X + (_anchor.Width - size.Width) / 2
            : area.X + (area.Width - size.Width) / 2;
        int y = _hasAnchor
            ? _anchor.Y + (_anchor.Height - size.Height) / 2
            : area.Y + (area.Height - size.Height) / 2;
        x = Math.Clamp(x, area.X + margin, Math.Max(area.X + margin, area.Right - size.Width - margin));
        y = Math.Clamp(y, area.Y + margin, Math.Max(area.Y + margin, area.Bottom - size.Height - margin));
        WindowPlacement.SetPhysicalBounds(Handle, new PixelRect(x, y, size.Width, size.Height));
    }

    private void ApplyLayout(float s, Size size)
    {
        _titleFont?.Dispose();
        _statusFont?.Dispose();
        _resultFont?.Dispose();
        _metaFont?.Dispose();
        _buttonFont?.Dispose();
        _titleFont = new Font("Microsoft YaHei UI", 15f * s, FontStyle.Bold, GraphicsUnit.Pixel);
        _statusFont = new Font("Microsoft YaHei UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        _resultFont = new Font("Microsoft YaHei UI", 13.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        _metaFont = new Font("Microsoft YaHei UI", 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        _buttonFont = new Font("Microsoft YaHei UI", 13f * s, FontStyle.Bold, GraphicsUnit.Pixel);

        _result.Font = _resultFont;
        _meta.Font = _metaFont;
        _closeFont?.Dispose();
        _closeFont = new Font("Microsoft YaHei UI", 16f * s, FontStyle.Regular, GraphicsUnit.Pixel);
        _copy.Font = _buttonFont;
        _close.Font = _closeFont;

        float pad = 18f * s;
        float headerHeight = 72f * s;
        float footerHeight = 52f * s;
        int width = size.Width;
        int height = size.Height;

        _header.Bounds = new Rectangle(0, 0, width, (int)Math.Round(headerHeight));
        _header.BackColor = Color.FromArgb(0xFA, 0xFB, 0xFC);

        float closeSize = 30f * s;
        _close.Bounds = new Rectangle(
            (int)Math.Round(width - pad - closeSize + 6f * s),
            (int)Math.Round(8f * s),
            (int)Math.Round(closeSize),
            (int)Math.Round(closeSize));

        int footerTop = height - (int)Math.Round(footerHeight);
        int resultLeft = (int)Math.Round(pad);
        int resultTop = (int)Math.Round(headerHeight + 12f * s);
        int resultWidth = Math.Max(10, width - (int)Math.Round(pad * 2));
        int resultHeight = Math.Max(10, footerTop - resultTop - (int)Math.Round(4f * s));
        _result.Bounds = new Rectangle(resultLeft, resultTop, resultWidth, resultHeight);

        Size buttonText = Forms.TextRenderer.MeasureText("复制文本", _buttonFont);
        int buttonW = buttonText.Width + (int)Math.Round(36f * s);
        int buttonH = buttonText.Height + (int)Math.Round(14f * s);
        _copy.Bounds = new Rectangle(
            width - (int)Math.Round(pad) - buttonW,
            footerTop + (int)Math.Round((footerHeight - buttonH) / 2f),
            buttonW,
            buttonH);

        int metaTop = footerTop + (int)Math.Round((footerHeight - _metaFont.GetHeight()) / 2f);
        _meta.Bounds = new Rectangle(
            (int)Math.Round(pad),
            metaTop,
            Math.Max(10, _copy.Left - (int)Math.Round(pad) - (int)Math.Round(8f * s)),
            (int)Math.Round(_metaFont.GetHeight()));

        if (size.Width > 0 && size.Height > 0)
        {
            using GraphicsPath path = RegionSelectorWindow.RoundedRect(
                new RectangleF(0, 0, size.Width, size.Height), 16f * s);
            Region?.Dispose();
            Region = new Region(path);
        }
    }

    private void OnHeaderPaint(object? sender, Forms.PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = _scale;
        using (var bg = new SolidBrush(Color.FromArgb(0xFA, 0xFB, 0xFC)))
        {
            g.FillRectangle(bg, _header.ClientRectangle);
        }
        using (var divider = new Pen(Color.FromArgb(0xEE, 0xF1, 0xF5), 1f))
        {
            g.DrawLine(divider, 0, _header.Height - 1, _header.Width, _header.Height - 1);
        }

        if (_titleFont is null || _statusFont is null)
            return;

        float pad = 18f * s;
        float titleTop = 10f * s;
        using (var titleBrush = new SolidBrush(Color.FromArgb(0x15, 0x1A, 0x24)))
        {
            g.DrawString("OCR 识别结果", _titleFont, titleBrush, pad, titleTop);
        }

        SizeF titleSize = g.MeasureString("OCR 识别结果", _titleFont);
        Size statusTextSize = Forms.TextRenderer.MeasureText(_statusText, _statusFont);
        float pillX = pad;
        float pillY = titleTop + titleSize.Height + 3f * s;
        float pillW = statusTextSize.Width + 16f * s;
        float pillH = statusTextSize.Height + 4f * s;
        var pillRect = new RectangleF(pillX, pillY, pillW, pillH);
        using (var pillPath = RegionSelectorWindow.RoundedRect(pillRect, pillH / 2f))
        using (var pillBrush = new SolidBrush(_statusSuccess
            ? Color.FromArgb(0xE7, 0xF5, 0xEE)
            : Color.FromArgb(0xED, 0xF2, 0xF7)))
        {
            g.FillPath(pillBrush, pillPath);
        }

        Forms.TextRenderer.DrawText(
            g,
            _statusText,
            _statusFont,
            new Rectangle(
                (int)Math.Round(pillX + 8f * s),
                (int)Math.Round(pillY + 2f * s),
                Math.Max(1, (int)Math.Round(pillW - 16f * s)),
                Math.Max(1, statusTextSize.Height)),
            _statusSuccess
                ? Color.FromArgb(0x2F, 0x6B, 0x4F)
                : Color.FromArgb(0x5B, 0x65, 0x77),
            Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.NoPadding);
    }

    private void OnHeaderMouseDown(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button != Forms.MouseButtons.Left)
            return;

        try
        {
            ReleaseCapture();
            if (Handle != IntPtr.Zero)
                SendMessage(Handle, WmNcLButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
        }
        catch
        {
            // ignore
        }
    }

    private void OnCopyClick()
    {
        string text = _result.Text;
        if (string.IsNullOrEmpty(text))
        {
            Close();
            return;
        }

        try
        {
            Forms.Clipboard.SetText(text);
        }
        catch
        {
            _copy.Text = "复制失败";
            _copy.Enabled = false;
            return;
        }

        Close();
    }

    protected override void OnKeyDown(Forms.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Forms.Keys.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    protected override void OnFormClosed(Forms.FormClosedEventArgs e)
    {
        _titleFont?.Dispose();
        _statusFont?.Dispose();
        _resultFont?.Dispose();
        _metaFont?.Dispose();
        _buttonFont?.Dispose();
        _closeFont?.Dispose();
        base.OnFormClosed(e);
    }

    private const int WmNcLButtonDown = 0x00A1;
    private const int HtCaption = 0x0002;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
