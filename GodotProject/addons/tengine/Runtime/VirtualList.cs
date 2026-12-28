using System;
using System.Collections.Generic;
using Godot;

namespace TEngine;

/// <summary>Fixed-height rows. Render must replace all item-specific text, state and data.</summary>
public sealed class VirtualList<T> : IDisposable
{
    private readonly ScrollContainer _viewport;
    private readonly Control _content = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    private readonly List<Control> _rows = new();
    private readonly Func<Control> _create;
    private readonly Action<Control,T,int> _render;
    private IReadOnlyList<T> _items = Array.Empty<T>();
    private readonly int _height;
    private int _first = -1;
    private bool _disposed;
    public int RowCount => _rows.Count;
    public int First => _first;

    public VirtualList(ScrollContainer viewport, int height, Func<Control> create, Action<Control,T,int> render)
    {
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (viewport.GetChildCount() > 0) throw new ArgumentException("Use an empty ScrollContainer.");
        _height = height;
        _create = create;
        _render = render;
        _viewport = viewport;
        viewport.AddChild(_content);
        viewport.GetVScrollBar().ValueChanged += Scroll;
        viewport.Resized += Refresh;
    }
    private void Scroll(double _) { if (_viewport.ScrollVertical / _height != _first) Refresh(); }
    public void SetItems(IReadOnlyList<T> items)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _items = items;
        _content.CustomMinimumSize = new(0, checked(_items.Count * _height));
        Refresh();
    }
    public void Refresh()
    {
        if (_disposed) return;
        int required = Math.Min(_items.Count, (int)Math.Ceiling(_viewport.Size.Y / _height) + 2);
        _first = Math.Min(Math.Max(0, _items.Count - 1), _viewport.ScrollVertical / _height);
        while (_rows.Count < required)
        {
            var item = _create();
            _content.AddChild(item);
            _rows.Add(item);
        }
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            int index = _first + i;
            row.Visible = i < required && index < _items.Count;
            if (!row.Visible) continue;
            row.Position = new(0, index * _height);
            row.Size = new(Math.Max(0,_viewport.Size.X - _viewport.GetVScrollBar().Size.X),_height);
            _render(row,_items[index],index);
        }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (GodotObject.IsInstanceValid(_viewport))
        {
            _viewport.GetVScrollBar().ValueChanged -= Scroll;
            _viewport.Resized -= Refresh;
        }
        if (GodotObject.IsInstanceValid(_content)) _content.QueueFree();
        _rows.Clear();
        _items = Array.Empty<T>();
    }
}
