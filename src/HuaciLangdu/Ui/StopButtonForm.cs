using System.Drawing.Drawing2D;
using HuaciLangdu.Capture;
using Point = System.Drawing.Point;

namespace HuaciLangdu.Ui;

/// <summary>
/// 朗读期间浮在主显示器上的圆形停止按钮。始终置顶，点击不抢焦点。
/// 原地点击停止；拖动超过阈值只改位置，不停止。
/// </summary>
internal sealed class StopButtonForm : Form
{
    private readonly DragClickTracker _tracker = new();
    private readonly System.Windows.Forms.Timer _topmostTimer;
    private Point _dragOrigin;
    private bool _hover;

    public event Action? StopRequested;
    public event Action<Point>? PositionCommitted;

    /// <summary>左键按下在圆点上。全局钩子要靠这个把整段手势排除出划词，即使松开时窗口已经隐藏。</summary>
    public event Action? GestureClaimed;

    /// <summary>屏幕坐标是否落在圆点里。钩子在窗口过程之前调用，用来在按下时记下归属。</summary>
    public bool ContainsScreenPoint(int screenX, int screenY)
    {
        if (!IsHandleCreated || !Visible) return false;
        var rect = RectangleToScreen(ClientRectangle);
        if (!rect.Contains(screenX, screenY)) return false;
        var local = PointToClient(new Point(screenX, screenY));
        var dx = local.X - ClientSize.Width / 2.0;
        var dy = local.Y - ClientSize.Height / 2.0;
        var radius = ClientSize.Width / 2.0;
        return dx * dx + dy * dy <= radius * radius + 1;
    }

    public StopButtonForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ControlBox = false;
        Text = "停止朗读";
        AccessibleName = "停止朗读";
        AccessibleRole = AccessibleRole.PushButton;
        var px = StopButtonPlacement.ButtonSize;
        Size = new Size(px, px);
        MinimumSize = new Size(px, px);
        MaximumSize = new Size(px, px);
        BackColor = Color.FromArgb(211, 47, 47);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        ApplyCircleRegion();

        _topmostTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _topmostTimer.Tick += (_, _) => KeepOnTop();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int wsExTopmost = 0x00000008;
            const int wsExToolwindow = 0x00000080;
            const int wsExNoactivate = 0x08000000;
            var cp = base.CreateParams;
            cp.ExStyle |= wsExTopmost | wsExToolwindow | wsExNoactivate;
            return cp;
        }
    }

    /// <summary>按给定左上角（会夹进主屏工作区）显示。已显示时只校正位置并重新置顶。</summary>
    public void Present(Point desiredTopLeft)
    {
        Location = StopButtonPlacement.Clamp(desiredTopLeft, StopButtonScreen.PrimaryWorkArea(), Width);
        if (!Visible)
            Show();
        if (!_topmostTimer.Enabled)
            _topmostTimer.Start();
        KeepOnTop();
    }

    /// <summary>设置里改了坐标时移动（仅在正在显示时）。不重新触发位置提交。</summary>
    public void MoveTo(Point desiredTopLeft)
    {
        if (!Visible) return;
        Location = StopButtonPlacement.Clamp(desiredTopLeft, StopButtonScreen.PrimaryWorkArea(), Width);
        KeepOnTop();
    }

    public void Dismiss()
    {
        if (_tracker.IsDragEngaged)
            PositionCommitted?.Invoke(Location);
        _tracker.Reset();
        Capture = false;
        Cursor = Cursors.Hand;
        _topmostTimer.Stop();
        if (Visible)
            Hide();
    }

    private void KeepOnTop()
    {
        if (!IsHandleCreated || !Visible) return;
        NativeMethods.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0,
            NativeMethods.SwpNomove | NativeMethods.SwpNosize | NativeMethods.SwpNoactivate);
    }

    private void ApplyCircleRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        using var path = new GraphicsPath();
        path.AddEllipse(0, 0, Width, Height);
        var next = new Region(path);
        var previous = Region;
        Region = next;
        previous?.Dispose();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplyCircleRegion();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        using var fill = new SolidBrush(_hover ? Color.FromArgb(229, 57, 53) : Color.FromArgb(211, 47, 47));
        g.FillEllipse(fill, bounds);
        using var ring = new Pen(Color.White, 2.2f);
        g.DrawEllipse(ring, bounds);
        var side = Math.Max(8, Width / 3);
        var square = new Rectangle((Width - side) / 2, (Height - side) / 2, side, side);
        using var white = new SolidBrush(Color.White);
        g.FillRectangle(white, square);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        GestureClaimed?.Invoke();
        _dragOrigin = Location;
        _tracker.OnDown(Cursor.Position);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_tracker.OnMove(Cursor.Position)) return;
        Cursor = Cursors.SizeAll;
        var now = Cursor.Position;
        var down = _tracker.DownPoint;
        Location = StopButtonPlacement.Clamp(
            new Point(_dragOrigin.X + (now.X - down.X), _dragOrigin.Y + (now.Y - down.Y)),
            StopButtonScreen.PrimaryWorkArea(),
            Width);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var click = _tracker.OnUp(out var wasDrag);
        Capture = false;
        Cursor = Cursors.Hand;
        if (wasDrag)
            PositionCommitted?.Invoke(Location);
        else if (click)
            StopRequested?.Invoke();
    }

    protected override void WndProc(ref Message m)
    {
        const int wmMouseActivate = 0x0021;
        const int maNoActivate = 3;
        if (m.Msg == wmMouseActivate)
        {
            m.Result = (IntPtr)maNoActivate;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _topmostTimer.Dispose();
        base.Dispose(disposing);
    }
}
