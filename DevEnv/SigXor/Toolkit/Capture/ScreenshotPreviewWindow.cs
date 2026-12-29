using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using DevEnv.Core.SigXor.Toolkit;
using DevEnv.Host.SigXor.Services;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.SigXor.Toolkit.Capture;

/// <summary>
/// 截图预览窗：按物理像素 1:1 显示选区，可拖动；取色模式下直接在预览图上放大取色。
/// 全部用 GDI+ 自绘（含放大镜卡片），不依赖 WPF。
/// </summary>
public sealed class ScreenshotPreviewWindow : Forms.Form
{
    private const int SampleRadius = 7;
    private const int GridSize = SampleRadius * 2 + 1;

    private readonly Forms.Timer _flashTimer;
    private Bitmap? _image;
    private PixelRect _screenRect;
    private double _scale = 1.0;
    private bool _dragging;
    private NativePoint _dragStartCursor;
    private PixelRect _dragStartRect;
    private bool _colorPicking;
    private bool _cursorInside;
    private int _cursorX;
    private int _cursorY;
    private int _cursorScreenX;
    private int _cursorScreenY;
    private byte _red;
    private byte _green;
    private byte _blue;
    private bool _useHex = true;
    private bool _copiedFlash;

    public ScreenshotPreviewWindow()
    {
        AutoScaleMode = Forms.AutoScaleMode.None;
        FormBorderStyle = Forms.FormBorderStyle.None;
        StartPosition = Forms.FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Color.Black;
        Cursor = Forms.Cursors.SizeAll;
        DoubleBuffered = true;
        SetStyle(
            Forms.ControlStyles.OptimizedDoubleBuffer
            | Forms.ControlStyles.AllPaintingInWmPaint
            | Forms.ControlStyles.UserPaint
            | Forms.ControlStyles.ResizeRedraw,
            true);

        _flashTimer = new Forms.Timer { Interval = 1200 };
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer.Stop();
            _copiedFlash = false;
            Invalidate();
        };
    }

    public event EventHandler<PixelRect>? DragPositionChanged;
    public event EventHandler<string>? ColorCopied;
    public event EventHandler? ColorPickEnded;

    public bool IsColorPicking => _colorPicking;

    protected override bool ShowWithoutActivation => true;

    public void ShowAt(Bitmap image, PixelRect screenRect, double scale)
    {
        _image = image;
        _screenRect = screenRect;
        _scale = scale > 0 ? scale : 1.0;
        Bounds = new Rectangle(screenRect.X, screenRect.Y, screenRect.Width, screenRect.Height);
        if (!Visible)
            Show();
        WindowPlacement.SetPhysicalBounds(Handle, screenRect);
        Invalidate();
    }

    /// <summary>进入取色模式：预览保持可见，在图片像素上直接取样。</summary>
    public void StartColorPick()
    {
        if (_image is null || _colorPicking)
            return;

        _colorPicking = true;
        _dragging = false;
        Capture = false;
        Cursor = Forms.Cursors.Cross;
        Activate();
        Focus();
        Capture = true;

        GetCursorPos(out NativePoint point);
        UpdateSampleFromScreen(point.X, point.Y);
        Invalidate();
    }

    /// <summary>退出取色模式，恢复拖动。</summary>
    public void StopColorPick()
    {
        if (!_colorPicking)
            return;

        _colorPicking = false;
        _flashTimer.Stop();
        _copiedFlash = false;
        Cursor = Forms.Cursors.SizeAll;
        Capture = false;
        Invalidate();
        ColorPickEnded?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(Forms.MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (_colorPicking)
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                CopyCurrentColor();
            }
            else if (e.Button == Forms.MouseButtons.Right)
            {
                StopColorPick();
            }
            return;
        }

        if (e.Button != Forms.MouseButtons.Left)
            return;

        GetCursorPos(out _dragStartCursor);
        _dragStartRect = _screenRect;
        _dragging = true;
        Capture = true;
    }

    protected override void OnMouseMove(Forms.MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_colorPicking)
        {
            GetCursorPos(out NativePoint point);
            UpdateSampleFromScreen(point.X, point.Y);
            Invalidate();
            return;
        }

        if (!_dragging)
            return;

        if ((Control.MouseButtons & Forms.MouseButtons.Left) == 0)
        {
            EndDrag();
            return;
        }

        GetCursorPos(out NativePoint current);
        int dx = current.X - _dragStartCursor.X;
        int dy = current.Y - _dragStartCursor.Y;
        _screenRect = new PixelRect(
            _dragStartRect.X + dx, _dragStartRect.Y + dy,
            _dragStartRect.Width, _dragStartRect.Height);
        WindowPlacement.SetPhysicalBounds(Handle, _screenRect);
        DragPositionChanged?.Invoke(this, _screenRect);
        Invalidate();
    }

    protected override void OnMouseUp(Forms.MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_colorPicking)
            return;
        if (!_dragging || e.Button != Forms.MouseButtons.Left)
            return;
        EndDrag();
    }

    protected override void OnKeyDown(Forms.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!_colorPicking)
            return;

        switch (e.KeyCode)
        {
            case Forms.Keys.Escape:
                StopColorPick();
                e.Handled = true;
                break;
            case Forms.Keys.C:
                CopyCurrentColor();
                e.Handled = true;
                break;
            case Forms.Keys.LShiftKey:
            case Forms.Keys.RShiftKey:
            case Forms.Keys.ShiftKey:
                _useHex = !_useHex;
                Invalidate();
                e.Handled = true;
                break;
            case Forms.Keys.W:
            case Forms.Keys.Up:
                Nudge(0, -1);
                e.Handled = true;
                break;
            case Forms.Keys.S:
            case Forms.Keys.Down:
                Nudge(0, 1);
                e.Handled = true;
                break;
            case Forms.Keys.A:
            case Forms.Keys.Left:
                Nudge(-1, 0);
                e.Handled = true;
                break;
            case Forms.Keys.D:
            case Forms.Keys.Right:
                Nudge(1, 0);
                e.Handled = true;
                break;
        }

        if (e.Handled)
            e.SuppressKeyPress = true;
    }

    protected override void OnPaint(Forms.PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (_image is not null)
            g.DrawImageUnscaled(_image, 0, 0);

        using (var borderPen = new Pen(Color.FromArgb(0xE0, 0x33, 0xA6, 0xFF), 1f))
        {
            g.DrawRectangle(borderPen, 0, 0, Math.Max(0, ClientSize.Width - 1), Math.Max(0, ClientSize.Height - 1));
        }

        if (_colorPicking)
            DrawPickOverlay(g);
    }

    private void DrawPickOverlay(Graphics g)
    {
        float s = (float)(_scale <= 0 ? 1.0 : _scale);
        float cardW = 184f * s;
        float cardH = 232f * s;
        float cursorX = _cursorScreenX - _screenRect.X;
        float cursorY = _cursorScreenY - _screenRect.Y;
        float x = cursorX + 24f * s;
        float y = cursorY + 24f * s;
        if (x + cardW > ClientSize.Width - 8f * s)
            x = cursorX - cardW - 24f * s;
        if (y + cardH > ClientSize.Height - 8f * s)
            y = cursorY - cardH - 24f * s;
        x = Math.Clamp(x, 8f * s, Math.Max(8f * s, ClientSize.Width - cardW - 8f * s));
        y = Math.Clamp(y, 8f * s, Math.Max(8f * s, ClientSize.Height - cardH - 8f * s));

        var cardRect = new RectangleF(x, y, cardW, cardH);
        using (var shadowPath = RegionSelectorWindow.RoundedRect(
            new RectangleF(x + 3f * s, y + 4f * s, cardW, cardH), 12f * s))
        using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
        {
            g.FillPath(shadow, shadowPath);
        }
        using (var cardPath = RegionSelectorWindow.RoundedRect(cardRect, 12f * s))
        using (var cardBg = new SolidBrush(Color.FromArgb(0xF2, 0x14, 0x14, 0x18)))
        using (var cardBorder = new Pen(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), 1f))
        {
            g.FillPath(cardBg, cardPath);
            g.DrawPath(cardBorder, cardPath);
        }

        const float pad = 8f;
        float magSize = 152f * s;
        float magX = x + (cardW - magSize) / 2f;
        float magY = y + pad * s;
        var magRect = new RectangleF(magX, magY, magSize, magSize);
        using (var magPath = RegionSelectorWindow.RoundedRect(magRect, 8f * s))
        using (var magBg = new SolidBrush(Color.FromArgb(0xFF, 0x0A, 0x0A, 0x0A)))
        using (var magBorder = new Pen(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF), 1f))
        {
            g.FillPath(magBg, magPath);
            g.DrawPath(magBorder, magPath);
        }

        DrawMagnifier(g, magRect);

        // 中心十字线与当前像素框
        using (var linePen = new Pen(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), 1f))
        {
            g.DrawLine(linePen, magRect.X + magRect.Width / 2f, magRect.Y, magRect.X + magRect.Width / 2f, magRect.Bottom);
            g.DrawLine(linePen, magRect.X, magRect.Y + magRect.Height / 2f, magRect.Right, magRect.Y + magRect.Height / 2f);
        }
        float cell = magSize / GridSize;
        var centerRect = new RectangleF(
            magRect.X + SampleRadius * cell,
            magRect.Y + SampleRadius * cell,
            cell, cell);
        using (var centerPen = new Pen(Color.FromArgb(0xFF, 0xFF, 0xD1, 0x66), 1.5f * s))
        {
            g.DrawRectangle(centerPen, centerRect.X, centerRect.Y, centerRect.Width, centerRect.Height);
        }

        // 色块 + 色值 + 提示
        float contentX = x + pad * s;
        float contentW = cardW - pad * 2 * s;
        float rowTop = magY + magSize + 8f * s;
        float swatchSize = 28f * s;
        var swatchRect = new RectangleF(contentX, rowTop + 2f * s, swatchSize, swatchSize);
        using (var swatchPath = RegionSelectorWindow.RoundedRect(swatchRect, 7f * s))
        using (var swatchBrush = new SolidBrush(Color.FromArgb(_red, _green, _blue)))
        using (var swatchBorder = new Pen(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF), 1f))
        {
            g.FillPath(swatchBrush, swatchPath);
            g.DrawPath(swatchBorder, swatchPath);
        }

        float textX = contentX + 36f * s;
        float textW = Math.Max(1f, contentW - 36f * s);
        string value = !_cursorInside
            ? "—"
            : _copiedFlash
                ? $"已复制 {FormatColor(_red, _green, _blue, _useHex)}"
                : FormatColor(_red, _green, _blue, _useHex);
        using (var valueFont = new Font("Consolas", 14f * s, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var valueBrush = new SolidBrush(Color.White))
        {
            g.DrawString(value, valueFont, valueBrush,
                new RectangleF(textX, rowTop, textW, 22f * s),
                new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
        }

        string hint = !_cursorInside
            ? "移到预览图内取色 · Esc 退出"
            : _useHex
                ? "点击/C 复制 · Shift→RGB · Esc 退出"
                : "点击/C 复制 · Shift→HEX · Esc 退出";
        using (var hintFont = new Font("Microsoft YaHei UI", 10.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var hintBrush = new SolidBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)))
        {
            g.DrawString(hint, hintFont, hintBrush,
                new RectangleF(textX, rowTop + 22f * s, textW, 36f * s));
        }
    }

    private void DrawMagnifier(Graphics g, RectangleF magRect)
    {
        if (_image is null)
            return;

        int sourceWidth = _image.Width;
        int sourceHeight = _image.Height;
        int cx = Math.Clamp(_cursorX, SampleRadius, Math.Max(SampleRadius, sourceWidth - 1 - SampleRadius));
        int cy = Math.Clamp(_cursorY, SampleRadius, Math.Max(SampleRadius, sourceHeight - 1 - SampleRadius));
        int left = cx - SampleRadius;
        int top = cy - SampleRadius;
        left = Math.Clamp(left, 0, Math.Max(0, sourceWidth - GridSize));
        top = Math.Clamp(top, 0, Math.Max(0, sourceHeight - GridSize));

        int readW = Math.Min(GridSize, sourceWidth - left);
        int readH = Math.Min(GridSize, sourceHeight - top);
        var pixels = new byte[GridSize * GridSize * 4];
        try
        {
            var rect = new Rectangle(left, top, readW, readH);
            BitmapData data = _image.LockBits(rect, ImageLockMode.ReadOnly, _image.PixelFormat);
            try
            {
                int stride = readW * 4;
                var row = new byte[stride];
                for (int rowIndex = 0; rowIndex < readH; rowIndex++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, rowIndex * data.Stride), row, 0, stride);
                    Buffer.BlockCopy(row, 0, pixels, rowIndex * GridSize * 4, stride);
                }
            }
            finally
            {
                _image.UnlockBits(data);
            }
        }
        catch
        {
            return;
        }

        float cell = magRect.Width / GridSize;
        for (int gy = 0; gy < GridSize; gy++)
        {
            for (int gx = 0; gx < GridSize; gx++)
            {
                int offset = (gy * GridSize + gx) * 4;
                byte b = pixels[offset];
                byte green = pixels[offset + 1];
                byte r = pixels[offset + 2];
                using var brush = new SolidBrush(Color.FromArgb(r, green, b));
                g.FillRectangle(brush, magRect.X + gx * cell, magRect.Y + gy * cell, cell + 1f, cell + 1f);
            }
        }

        // 格线：轻微压暗，和每个像素格区分开
        using var gridPen = new Pen(Color.FromArgb(36, 0, 0, 0), 1f);
        for (int i = 1; i < GridSize; i++)
        {
            float pos = magRect.X + i * cell;
            g.DrawLine(gridPen, pos, magRect.Y, pos, magRect.Bottom);
            pos = magRect.Y + i * cell;
            g.DrawLine(gridPen, magRect.X, pos, magRect.Right, pos);
        }
    }

    private void EndDrag()
    {
        _dragging = false;
        Capture = false;
        DragPositionChanged?.Invoke(this, _screenRect);
    }

    private void UpdateSampleFromScreen(int screenX, int screenY)
    {
        if (_image is null)
            return;

        _cursorScreenX = screenX;
        _cursorScreenY = screenY;
        int rawX = screenX - _screenRect.X;
        int rawY = screenY - _screenRect.Y;
        _cursorInside = rawX >= 0 && rawY >= 0
            && rawX < _image.Width && rawY < _image.Height;
        _cursorX = Math.Clamp(rawX, 0, Math.Max(0, _image.Width - 1));
        _cursorY = Math.Clamp(rawY, 0, Math.Max(0, _image.Height - 1));
        RefreshSample();
    }

    private void Nudge(int dx, int dy)
    {
        if (_image is null)
            return;

        _cursorX = Math.Clamp(_cursorX + dx, 0, Math.Max(0, _image.Width - 1));
        _cursorY = Math.Clamp(_cursorY + dy, 0, Math.Max(0, _image.Height - 1));
        _cursorInside = true;
        _cursorScreenX = _screenRect.X + _cursorX;
        _cursorScreenY = _screenRect.Y + _cursorY;
        RefreshSample();
    }

    private void RefreshSample()
    {
        if (_image is null)
            return;
        Color color = _image.GetPixel(_cursorX, _cursorY);
        _red = color.R;
        _green = color.G;
        _blue = color.B;
        Invalidate();
    }

    private void CopyCurrentColor()
    {
        if (!_cursorInside)
            return;

        string value = FormatColor(_red, _green, _blue, _useHex);
        try
        {
            Forms.Clipboard.SetText(value);
        }
        catch
        {
            return;
        }

        _copiedFlash = true;
        Invalidate();
        _flashTimer.Stop();
        _flashTimer.Start();
        ColorCopied?.Invoke(this, value);
    }

    private static string FormatColor(byte r, byte g, byte b, bool hex) =>
        hex ? $"#{r:X2}{g:X2}{b:X2}" : $"RGB({r}, {g}, {b})";

    protected override void OnFormClosed(Forms.FormClosedEventArgs e)
    {
        _flashTimer.Stop();
        _flashTimer.Dispose();
        DragPositionChanged = null;
        ColorCopied = null;
        ColorPickEnded = null;
        base.OnFormClosed(e);
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }
}
