using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using DevEnv.Core.SigXor.Toolkit;
using DevEnv.Host.SigXor.Services;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.SigXor.Toolkit.Capture;

/// <summary>
/// 截图工具条：深色圆角胶囊 + 线性图标（GDI+ 自绘，不依赖 WPF）。
/// 功能按钮：OCR 识别 / 取色 / 复制图片 / 保存 / 完成，支持拖动与瞬时提示文案。
/// </summary>
public sealed class ScreenshotToolbarWindow : Forms.Form
{
    private enum ToolId
    {
        Ocr,
        ColorPick,
        Copy,
        Save,
        Done,
    }

    private sealed class ToolButton
    {
        public ToolId? Id;
        public string Label = "";
        public bool Accent;
        public bool Primary;
        public bool Separator;
        public RectangleF Bounds;
    }

    private static readonly Color SurfaceColor = Color.FromArgb(0x1A, 0x1B, 0x22);
    private static readonly Color PrimaryColor = Color.FromArgb(0xFF, 0x3B, 0x82, 0xF6);
    private static readonly Color PrimaryHoverColor = Color.FromArgb(0xFF, 0x4D, 0x8E, 0xFF);
    private static readonly Color PrimaryPressedColor = Color.FromArgb(0xFF, 0x25, 0x63, 0xEB);
    private static readonly Color AccentColor = Color.FromArgb(0x24, 0x5B, 0x9B, 0xFF);
    private static readonly Color AccentHoverColor = Color.FromArgb(0x38, 0x5B, 0x9B, 0xFF);
    private static readonly Color AccentPressedColor = Color.FromArgb(0x1F, 0x4B, 0x8B, 0xE0);
    private static readonly Color NormalHoverColor = Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF);
    private static readonly Color NormalPressedColor = Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF);

    private readonly ScreenService _screenService;
    private readonly Forms.Timer _toastTimer;
    private readonly List<ToolButton> _buttons = [];
    private Font? _buttonFont;
    private Font? _boldFont;
    private Font? _statusFont;
    private PixelRect _anchor;
    private string _toastMessage = "";
    private float _scale = 1f;
    private int _hoverIndex = -1;
    private int _pressedIndex = -1;
    private bool _ocrEnabled;
    private bool _colorPickEnabled;
    private bool _copyEnabled = true;
    private bool _saveEnabled = true;
    private bool _doneEnabled = true;
    private bool _layoutDirty = true;
    private RectangleF _statusRect;

    public ScreenshotToolbarWindow(ScreenService screens)
    {
        _screenService = screens;

        AutoScaleMode = Forms.AutoScaleMode.None;
        FormBorderStyle = Forms.FormBorderStyle.None;
        StartPosition = Forms.FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = SurfaceColor;
        DoubleBuffered = true;
        SetStyle(
            Forms.ControlStyles.OptimizedDoubleBuffer
            | Forms.ControlStyles.AllPaintingInWmPaint
            | Forms.ControlStyles.UserPaint
            | Forms.ControlStyles.ResizeRedraw,
            true);

        _toastTimer = new Forms.Timer { Interval = 1800 };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            HideToast();
        };
    }

    public event EventHandler? OcrRequested;
    public event EventHandler? ColorPickRequested;
    public event EventHandler? CopyRequested;
    public event EventHandler? SaveRequested;
    public event EventHandler? DoneRequested;

    protected override bool ShowWithoutActivation => true;

    public void ShowAt(PixelRect anchor)
    {
        _anchor = anchor;
        _layoutDirty = true;
        ApplyLayout();
        Show();
        Reposition();
    }

    public void MoveNear(PixelRect anchor)
    {
        _anchor = anchor;
        Reposition();
    }

    public void SetOcrEnabled(bool enabled)
    {
        _ocrEnabled = enabled;
        Invalidate();
    }

    public void SetColorPickEnabled(bool enabled)
    {
        _colorPickEnabled = enabled;
        Invalidate();
    }

    public void ShowToast(string message)
    {
        _toastMessage = message ?? "";
        _layoutDirty = true;
        ApplyLayout();
        Reposition();
        Invalidate();
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        if (_toastMessage.Length == 0)
            return;
        _toastMessage = "";
        _layoutDirty = true;
        ApplyLayout();
        Reposition();
        Invalidate();
    }

    public void SetBusy(string message)
    {
        _ocrEnabled = false;
        _colorPickEnabled = false;
        _copyEnabled = false;
        _saveEnabled = false;
        _doneEnabled = false;
        ShowToast(message);
        Invalidate();
    }

    public void SetIdle()
    {
        _ocrEnabled = false;
        _colorPickEnabled = false;
        _copyEnabled = true;
        _saveEnabled = true;
        _doneEnabled = true;
        HideToast();
        Invalidate();
    }

    private bool IsEnabled(ToolId id) => id switch
    {
        ToolId.Ocr => _ocrEnabled,
        ToolId.ColorPick => _colorPickEnabled,
        ToolId.Copy => _copyEnabled,
        ToolId.Save => _saveEnabled,
        ToolId.Done => _doneEnabled,
        _ => false,
    };

    private void EnsureFonts(float scale)
    {
        if (_buttonFont is not null && Math.Abs(_scale - scale) < 0.001f)
            return;

        _buttonFont?.Dispose();
        _boldFont?.Dispose();
        _statusFont?.Dispose();
        _scale = scale;
        _buttonFont = new Font("Microsoft YaHei UI", 12.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _boldFont = new Font("Microsoft YaHei UI", 12.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        _statusFont = new Font("Microsoft YaHei UI", 11f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private void ApplyLayout()
    {
        double rawScale = _anchor.Width > 0 && _anchor.Height > 0
            ? _screenService.GetScaleForPoint(_anchor.X + _anchor.Width / 2, _anchor.Y + _anchor.Height / 2)
            : 1.0;
        float s = (float)(rawScale > 0 ? rawScale : 1.0);
        EnsureFonts(s);
        _layoutDirty = false;

        _buttons.Clear();
        _buttons.Add(new ToolButton { Id = ToolId.Ocr, Label = "OCR 识别", Accent = true });
        _buttons.Add(new ToolButton { Id = ToolId.ColorPick, Label = "取色" });
        _buttons.Add(new ToolButton { Separator = true });
        _buttons.Add(new ToolButton { Id = ToolId.Copy, Label = "复制图片" });
        _buttons.Add(new ToolButton { Id = ToolId.Save, Label = "保存" });
        _buttons.Add(new ToolButton { Separator = true });
        _buttons.Add(new ToolButton { Id = ToolId.Done, Label = "完成", Primary = true });

        const float pad = 6f;
        const float buttonHeight = 30f;
        const float gap = 2f;
        float x = pad * s;
        float top = pad * s;
        foreach (ToolButton button in _buttons)
        {
            if (button.Separator)
            {
                float width = 9f * s;
                button.Bounds = new RectangleF(x, top, width, buttonHeight * s);
                x += width;
                continue;
            }

            Font font = button.Accent || button.Primary ? _boldFont! : _buttonFont!;
            Size textSize = Forms.TextRenderer.MeasureText(button.Label, font);
            float hPad = (button.Primary ? 12f : 10f) * s;
            float widthPx = hPad * 2 + 16f * s + 6f * s + textSize.Width;
            button.Bounds = new RectangleF(x, top, widthPx, buttonHeight * s);
            x += widthPx + gap * s;
        }

        float surfacePad = 6f * s;
        float totalWidth = x - gap * s + surfacePad;
        float statusHeight = 0;
        if (_toastMessage.Length > 0)
        {
            int statusTextWidth = Forms.TextRenderer.MeasureText(_toastMessage, _statusFont!).Width;
            statusHeight = 4f * s + _statusFont!.GetHeight() + 2f * s;
            totalWidth = Math.Max(totalWidth, statusTextWidth + 16f * s);
        }
        float totalHeight = pad * s + buttonHeight * s + statusHeight + surfacePad;

        var desired = new Size((int)Math.Ceiling(totalWidth), (int)Math.Ceiling(totalHeight));
        if (ClientSize != desired)
            ClientSize = desired;

        _statusRect = new RectangleF(
            surfacePad,
            pad * s + buttonHeight * s + 2f * s,
            Math.Max(1, desired.Width - surfacePad * 2),
            Math.Max(1, statusHeight));

        UpdateRegion(desired, 14f * s);
    }

    private void UpdateRegion(Size size, float radius)
    {
        if (size.Width <= 0 || size.Height <= 0)
            return;
        using GraphicsPath path = RegionSelectorWindow.RoundedRect(
            new RectangleF(0, 0, size.Width, size.Height), radius);
        Region?.Dispose();
        Region = new Region(path);
    }

    private void Reposition()
    {
        if (!Visible)
            return;

        int width = ClientSize.Width;
        int height = ClientSize.Height;
        if (width <= 0) width = 360;
        if (height <= 0) height = 56;
        Forms.Screen? screen = _screenService.GetScreenForRect(_anchor);
        PixelRect area = screen is null
            ? new PixelRect(0, 0, 1920, 1080)
            : _screenService.GetWorkingArea(screen);
        PixelRect placed = PixelRect.PlaceNear(_anchor, area, width, height, gap: 10);
        WindowPlacement.SetPhysicalBounds(Handle, placed);
    }

    protected override void OnPaint(Forms.PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_layoutDirty)
            ApplyLayout();

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var background = new SolidBrush(SurfaceColor))
        {
            g.FillRectangle(background, ClientRectangle);
        }

        float s = _scale;
        for (int i = 0; i < _buttons.Count; i++)
        {
            ToolButton button = _buttons[i];
            if (button.Separator)
            {
                float lineX = button.Bounds.X + button.Bounds.Width / 2f;
                using var sepPen = new Pen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF), 1f);
                g.DrawLine(sepPen, lineX, button.Bounds.Y + 6f * s, lineX, button.Bounds.Bottom - 6f * s);
                continue;
            }

            bool enabled = IsEnabled(button.Id!.Value);
            bool hover = enabled && i == _hoverIndex;
            bool pressed = enabled && i == _pressedIndex;
            Color backgroundUnder = FillButton(g, button, enabled, hover, pressed, s);

            Color foreground = button.Primary
                ? Color.White
                : button.Accent
                    ? (hover && enabled ? Color.White : Color.FromArgb(0xDC, 0xEA, 0xFF))
                    : Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF);
            if (!enabled)
                foreground = Blend(foreground, backgroundUnder, 0.42f);

            float hPad = (button.Primary ? 12f : 10f) * s;
            var iconRect = new RectangleF(
                button.Bounds.X + hPad,
                button.Bounds.Y + (button.Bounds.Height - 16f * s) / 2f,
                16f * s, 16f * s);
            DrawIcon(g, button.Id.Value, iconRect, foreground, s);

            Font font = button.Accent || button.Primary ? _boldFont! : _buttonFont!;
            var textRect = new RectangleF(
                iconRect.Right + 6f * s,
                button.Bounds.Y,
                button.Bounds.Right - iconRect.Right - 6f * s - hPad,
                button.Bounds.Height);
            var flags = Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.Left
                | Forms.TextFormatFlags.NoPadding | Forms.TextFormatFlags.SingleLine;
            Forms.TextRenderer.DrawText(
                g,
                button.Label,
                font,
                Rectangle.Round(textRect),
                foreground,
                flags);
        }

        if (_toastMessage.Length > 0 && _statusFont is not null)
        {
            Forms.TextRenderer.DrawText(
                g,
                _toastMessage,
                _statusFont,
                Rectangle.Round(_statusRect),
                Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF),
                Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter
                | Forms.TextFormatFlags.EndEllipsis | Forms.TextFormatFlags.SingleLine);
        }
    }

    /// <summary>绘制按钮底色并返回按钮区域最终的不透明近似底色（用于计算禁用态文字色）。</summary>
    private static Color FillButton(Graphics g, ToolButton button, bool enabled, bool hover, bool pressed, float s)
    {
        Color background;
        bool fill = true;
        if (button.Primary)
        {
            Color baseColor = pressed ? PrimaryPressedColor : hover ? PrimaryHoverColor : PrimaryColor;
            background = enabled ? baseColor : Blend(baseColor, SurfaceColor, 0.42f);
        }
        else if (button.Accent)
        {
            Color baseColor = pressed ? AccentPressedColor : hover ? AccentHoverColor : AccentColor;
            // AccentColor 自带低透明度（约 14% 蓝），叠加到深色底上得到不透明近似色。
            background = Blend(Color.FromArgb(0x5B, 0x9B, 0xFF), SurfaceColor, 0x24 / 255f);
            if (pressed)
                background = Blend(Color.FromArgb(0x4B, 0x8B, 0xE0), SurfaceColor, 0x1F / 255f);
            else if (hover)
                background = Blend(Color.FromArgb(0x5B, 0x9B, 0xFF), SurfaceColor, 0x38 / 255f);
            if (!enabled)
                background = Blend(background, SurfaceColor, 0.42f);
        }
        else if (enabled && pressed)
        {
            background = Blend(Color.White, SurfaceColor, 0x2E / 255f);
        }
        else if (enabled && hover)
        {
            background = Blend(Color.White, SurfaceColor, 0x1F / 255f);
        }
        else
        {
            background = SurfaceColor;
            fill = false;
        }

        if (!fill)
            return background;

        using GraphicsPath path = RegionSelectorWindow.RoundedRect(button.Bounds, 8f * s);
        using var brush = new SolidBrush(background);
        g.FillPath(brush, path);
        return background;
    }

    private static Color Blend(Color foreground, Color background, float alpha)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(foreground.R * alpha + background.R * (1 - alpha)),
            (int)Math.Round(foreground.G * alpha + background.G * (1 - alpha)),
            (int)Math.Round(foreground.B * alpha + background.B * (1 - alpha)));
    }

    private static void DrawIcon(Graphics g, ToolId id, RectangleF r, Color color, float s)
    {
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        float px(float v) => x + v / 16f * w;
        float py(float v) => y + v / 16f * h;
        using var pen = new Pen(color, Math.Max(1f, 1.5f * s))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };

        switch (id)
        {
            case ToolId.Ocr:
            {
                // 四个角括号
                g.DrawLines(pen, [new PointF(px(2.5f), py(5.5f)), new PointF(px(2.5f), py(3.5f)), new PointF(px(4.5f), py(3f))]);
                g.DrawLines(pen, [new PointF(px(10.5f), py(2.5f)), new PointF(px(12.5f), py(2.5f)), new PointF(px(13.5f), py(3.5f)), new PointF(px(13.5f), py(5.5f))]);
                g.DrawLines(pen, [new PointF(px(13.5f), py(10.5f)), new PointF(px(13.5f), py(12.5f)), new PointF(px(12.5f), py(13.5f)), new PointF(px(10.5f), py(13.5f))]);
                g.DrawLines(pen, [new PointF(px(5.5f), py(13.5f)), new PointF(px(3.5f), py(13.5f)), new PointF(px(2.5f), py(12.5f)), new PointF(px(2.5f), py(10.5f))]);
                g.DrawLine(pen, px(5.5f), py(6.2f), px(10.5f), py(6.2f));
                g.DrawLine(pen, px(8f), py(6.2f), px(8f), py(10.8f));
                break;
            }
            case ToolId.ColorPick:
            {
                g.DrawPolygon(pen,
                [
                    new PointF(px(3f), py(13f)),
                    new PointF(px(4.7f), py(9.7f)),
                    new PointF(px(9.7f), py(4.7f)),
                    new PointF(px(11.2f), py(2.2f)),
                    new PointF(px(13.8f), py(4.8f)),
                    new PointF(px(11.3f), py(6.3f)),
                    new PointF(px(6.3f), py(11.3f)),
                ]);
                g.DrawLine(pen, px(9.7f), py(4.7f), px(11.3f), py(6.3f));
                break;
            }
            case ToolId.Copy:
            {
                g.DrawRectangle(pen, px(3f), py(3f), w * 7.5f / 16f, h * 7.5f / 16f);
                g.DrawRectangle(pen, px(4.5f), py(5.5f), w * 8.5f / 16f, h * 8.5f / 16f);
                break;
            }
            case ToolId.Save:
            {
                g.DrawLine(pen, px(8f), py(2.5f), px(8f), py(10f));
                g.DrawLines(pen, [new PointF(px(5f), py(7.2f)), new PointF(px(8f), py(10.2f)), new PointF(px(11f), py(7.2f))]);
                g.DrawLines(pen, [new PointF(px(2.8f), py(10.8f)), new PointF(px(2.8f), py(12.8f)), new PointF(px(3.7f), py(13.7f)), new PointF(px(12.3f), py(13.7f)), new PointF(px(13.2f), py(12.8f)), new PointF(px(13.2f), py(10.8f))]);
                break;
            }
            case ToolId.Done:
            {
                using var checkPen = new Pen(color, Math.Max(1f, 1.9f * s))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round,
                };
                g.DrawLines(checkPen, [new PointF(px(3f), py(8.4f)), new PointF(px(6.5f), py(11.9f)), new PointF(px(13f), py(4.6f))]);
                break;
            }
        }
    }

    private int HitTest(Point point)
    {
        for (int i = 0; i < _buttons.Count; i++)
        {
            ToolButton button = _buttons[i];
            if (button.Separator || button.Id is null || !IsEnabled(button.Id.Value))
                continue;
            if (button.Bounds.Contains(point))
                return i;
        }
        return -1;
    }

    protected override void OnMouseMove(Forms.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit != _hoverIndex)
        {
            _hoverIndex = hit;
            Cursor = hit >= 0 ? Forms.Cursors.Hand : Forms.Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Cursor = Forms.Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(Forms.MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != Forms.MouseButtons.Left)
            return;

        int hit = HitTest(e.Location);
        if (hit >= 0)
        {
            _pressedIndex = hit;
            Invalidate();
            return;
        }

        if (IsInsideButton(e.Location))
            return;

        // 空白区域拖动窗口
        try
        {
            ReleaseCapture();
            SendMessage(Handle, WmNcLButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
        }
        catch
        {
            // ignore
        }
    }

    protected override void OnMouseUp(Forms.MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != Forms.MouseButtons.Left)
            return;

        int pressed = _pressedIndex;
        _pressedIndex = -1;
        if (pressed < 0 || pressed >= _buttons.Count)
            return;

        ToolButton button = _buttons[pressed];
        if (button.Id is { } id && IsEnabled(id) && button.Bounds.Contains(e.Location))
        {
            switch (id)
            {
                case ToolId.Ocr: OcrRequested?.Invoke(this, EventArgs.Empty); break;
                case ToolId.ColorPick: ColorPickRequested?.Invoke(this, EventArgs.Empty); break;
                case ToolId.Copy: CopyRequested?.Invoke(this, EventArgs.Empty); break;
                case ToolId.Save: SaveRequested?.Invoke(this, EventArgs.Empty); break;
                case ToolId.Done: DoneRequested?.Invoke(this, EventArgs.Empty); break;
            }
        }
        Invalidate();
    }

    private bool IsInsideButton(Point point)
    {
        foreach (ToolButton button in _buttons)
        {
            if (!button.Separator && button.Bounds.Contains(point))
                return true;
        }
        return false;
    }

    protected override void OnFormClosed(Forms.FormClosedEventArgs e)
    {
        _toastTimer.Stop();
        _toastTimer.Dispose();
        _buttonFont?.Dispose();
        _boldFont?.Dispose();
        _statusFont?.Dispose();
        _buttonFont = null;
        _boldFont = null;
        _statusFont = null;
        OcrRequested = null;
        ColorPickRequested = null;
        CopyRequested = null;
        SaveRequested = null;
        DoneRequested = null;
        base.OnFormClosed(e);
    }

    private const int WmNcLButtonDown = 0x00A1;
    private const int HtCaption = 0x0002;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
