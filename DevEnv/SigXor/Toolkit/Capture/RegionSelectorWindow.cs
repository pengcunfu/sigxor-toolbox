using System.Drawing;
using System.Drawing.Drawing2D;
using DevEnv.Core.SigXor.Toolkit;
using DevEnv.Host.SigXor.Services;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.SigXor.Toolkit.Capture;

/// <summary>
/// 全屏选区遮罩窗口：普通无边框 WinForms 窗体 + 截图底图，选区外压暗靠 GDI+ 半透明矩形绘制。
/// 不是分层透明窗口，避免整屏合成拖慢拖选。
/// </summary>
public sealed class RegionSelectorWindow : Forms.Form
{
    private static readonly Color DimColor = Color.FromArgb(0x6B, 0x00, 0x00, 0x00);
    private static readonly Color BorderColor = Color.FromArgb(0x33, 0xA6, 0xFF);

    private readonly PixelRect _virtualBounds;
    private readonly Bitmap? _screenshot;
    private PointF _start;
    private PointF _end;
    private bool _dragging;
    private bool _settled;

    public RegionSelectorWindow(Bitmap? screenshot, PixelRect virtualBounds, double scale)
    {
        _screenshot = screenshot;
        _virtualBounds = virtualBounds;

        AutoScaleMode = Forms.AutoScaleMode.None;
        FormBorderStyle = Forms.FormBorderStyle.None;
        StartPosition = Forms.FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        BackColor = Color.Black;
        Text = "区域截图";
        Cursor = Forms.Cursors.Cross;
        DoubleBuffered = true;
        SetStyle(
            Forms.ControlStyles.OptimizedDoubleBuffer
            | Forms.ControlStyles.AllPaintingInWmPaint
            | Forms.ControlStyles.UserPaint
            | Forms.ControlStyles.ResizeRedraw,
            true);

        if (virtualBounds.Width > 0 && virtualBounds.Height > 0)
        {
            Bounds = new Rectangle(virtualBounds.X, virtualBounds.Y, virtualBounds.Width, virtualBounds.Height);
        }
    }

    public event EventHandler<PixelRect>? SelectionConfirmed;
    public event EventHandler? SelectionCancelled;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        WindowPlacement.SetPhysicalBounds(Handle, _virtualBounds, activate: true);
        Activate();
        Focus();
        Invalidate();
    }

    protected override void OnMouseDown(Forms.MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (_settled)
            return;

        if (e.Button == Forms.MouseButtons.Right)
        {
            Cancel();
            return;
        }

        if (e.Button != Forms.MouseButtons.Left)
            return;

        if (e.Clicks >= 2)
        {
            Confirm(new PixelRect(0, 0, _virtualBounds.Width, _virtualBounds.Height));
            return;
        }

        _start = e.Location;
        _end = e.Location;
        _dragging = true;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(Forms.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging || _settled)
            return;

        _end = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(Forms.MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging || _settled || e.Button != Forms.MouseButtons.Left)
            return;

        _dragging = false;
        Capture = false;
        _end = e.Location;
        Invalidate();

        PixelRect rect = GetSelectionPhysical();
        if (rect.Width >= 4 && rect.Height >= 4)
        {
            Confirm(rect);
        }
        else
        {
            _start = _end = PointF.Empty;
            Invalidate();
        }
    }

    protected override void OnKeyDown(Forms.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Forms.Keys.Escape)
        {
            Cancel();
            e.Handled = true;
            return;
        }

        if (e.KeyCode is Forms.Keys.Enter or Forms.Keys.Return && !_dragging)
        {
            PixelRect rect = GetSelectionPhysical();
            if (rect.Width >= 4 && rect.Height >= 4)
            {
                Confirm(rect);
                e.Handled = true;
            }
        }
    }

    protected override void OnPaint(Forms.PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (_screenshot is not null)
            g.DrawImageUnscaled(_screenshot, 0, 0);

        int bw = ClientSize.Width;
        int bh = ClientSize.Height;
        double scale = GetScale();
        DrawHint(g, bw, scale);

        float left = Math.Min(_start.X, _end.X);
        float top = Math.Min(_start.Y, _end.Y);
        float width = Math.Abs(_end.X - _start.X);
        float height = Math.Abs(_end.Y - _start.Y);
        if (width < 1 || height < 1)
            return;

        using (var dim = new SolidBrush(DimColor))
        {
            g.FillRectangle(dim, 0, 0, bw, top);
            g.FillRectangle(dim, 0, top + height, bw, bh - top - height);
            g.FillRectangle(dim, 0, top, left, height);
            g.FillRectangle(dim, left + width, top, bw - left - width, height);
        }

        using (var borderPen = new Pen(BorderColor, Math.Max(1f, 1.5f * (float)scale)))
        {
            g.DrawRectangle(borderPen, left, top, width, height);
        }

        PixelRect physical = GetSelectionPhysical();
        string label = $"{physical.Width} × {physical.Height}";
        using var labelFont = new Font("Consolas", 12f * (float)scale, FontStyle.Regular, GraphicsUnit.Pixel);
        SizeF textSize = g.MeasureString(label, labelFont);
        float padX = 7f * (float)scale;
        float padY = 3f * (float)scale;
        float labelW = textSize.Width + padX * 2;
        float labelH = textSize.Height + padY * 2;
        float labelTop = top - labelH - 6f * (float)scale;
        if (labelTop < 4)
            labelTop = top + height + 4f * (float)scale;

        var labelRect = new RectangleF(left, labelTop, labelW, labelH);
        using (var path = RoundedRect(labelRect, 5f * (float)scale))
        using (var bg = new SolidBrush(Color.FromArgb(0xE0, 0x1B, 0x1C, 0x22)))
        using (var border = new Pen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF), 1f))
        {
            g.FillPath(bg, path);
            g.DrawPath(border, path);
        }
        using (var textBrush = new SolidBrush(Color.White))
        {
            g.DrawString(label, labelFont, textBrush, labelRect.X + padX, labelRect.Y + padY);
        }
    }

    private void DrawHint(Graphics g, int clientWidth, double scale)
    {
        const string hint = "拖动选择区域 · 双击截全屏 · Enter 确认 · Esc/右键取消";
        using var font = new Font("Microsoft YaHei UI", 13f * (float)scale, FontStyle.Regular, GraphicsUnit.Pixel);
        SizeF textSize = g.MeasureString(hint, font);
        float padX = 12f * (float)scale;
        float padY = 6f * (float)scale;
        float width = textSize.Width + padX * 2;
        float height = textSize.Height + padY * 2;
        float x = Math.Max(8f * (float)scale, (clientWidth - width) / 2);
        float y = 16f * (float)scale;
        var rect = new RectangleF(x, y, width, height);

        using var path = RoundedRect(rect, 10f * (float)scale);
        using var bg = new SolidBrush(Color.FromArgb(0x99, 0x1B, 0x1C, 0x22));
        using var border = new Pen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), 1f);
        g.FillPath(bg, path);
        g.DrawPath(border, path);
        using var textBrush = new SolidBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF));
        g.DrawString(hint, font, textBrush, x + padX, y + padY);
    }

    private double GetScale() => DeviceDpi > 0 ? DeviceDpi / 96.0 : 1.0;

    private PixelRect GetSelectionPhysical()
    {
        int x0 = (int)Math.Round(Math.Min(_start.X, _end.X));
        int y0 = (int)Math.Round(Math.Min(_start.Y, _end.Y));
        int x1 = (int)Math.Round(Math.Max(_start.X, _end.X));
        int y1 = (int)Math.Round(Math.Max(_start.Y, _end.Y));
        return PixelRect.Normalize(x0, y0, x1, y1);
    }

    private void Confirm(PixelRect rect)
    {
        if (_settled)
            return;
        _settled = true;
        SelectionConfirmed?.Invoke(this, rect);
    }

    private void Cancel()
    {
        if (_settled)
            return;
        _settled = true;
        SelectionCancelled?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnFormClosed(Forms.FormClosedEventArgs e)
    {
        if (!_settled)
        {
            _settled = true;
            SelectionCancelled?.Invoke(this, EventArgs.Empty);
        }
        base.OnFormClosed(e);
    }

    internal static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float r = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2);
        if (r <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.X, bounds.Y, r * 2, r * 2, 180, 90);
        path.AddArc(bounds.Right - r * 2, bounds.Y, r * 2, r * 2, 270, 90);
        path.AddArc(bounds.Right - r * 2, bounds.Bottom - r * 2, r * 2, r * 2, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - r * 2, r * 2, r * 2, 90, 90);
        path.CloseFigure();
        return path;
    }
}
