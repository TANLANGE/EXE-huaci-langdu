using System.Drawing;

namespace HuaciLangdu.Ui;

/// <summary>区分「原地点击」和「拖拽」。只有按下后移动超过阈值才算拖，松手时拖拽不应当触发停止。</summary>
internal sealed class DragClickTracker
{
    private Point _down;
    private bool _downActive;
    private bool _dragged;

    public bool IsDragEngaged => _downActive && _dragged;

    public void Reset()
    {
        _downActive = false;
        _dragged = false;
    }

    public void OnDown(Point screen)
    {
        _downActive = true;
        _dragged = false;
        _down = screen;
    }

    /// <summary>返回当前是否已经进入拖拽。</summary>
    public bool OnMove(Point screen)
    {
        if (!_downActive) return false;
        if (!_dragged && StopButtonPlacement.ExceedsDragThreshold(_down, screen))
            _dragged = true;
        return _dragged;
    }

    public Point DownPoint => _down;

    /// <summary>返回 true 表示这是一次点击（应停止）。wasDrag 为 true 时调用方只保存位置。</summary>
    public bool OnUp(out bool wasDrag)
    {
        wasDrag = _downActive && _dragged;
        var click = _downActive && !_dragged;
        _downActive = false;
        _dragged = false;
        return click;
    }
}
