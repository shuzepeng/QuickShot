namespace QuickShot.Core;

/// <summary>快照式撤销重做：每次修改 Push 一份新状态。</summary>
public sealed class SnapshotStack<T> where T : class
{
    private readonly Stack<T> _undo = new();
    private readonly Stack<T> _redo = new();
    public T? Current { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Reset(T state) { _undo.Clear(); _redo.Clear(); Current = state; }

    public void Push(T next)
    {
        if (Current != null) _undo.Push(Current);
        Current = next;
        _redo.Clear();
    }

    public T? Undo()
    {
        if (!CanUndo) return Current;
        _redo.Push(Current!);
        Current = _undo.Pop();
        return Current;
    }

    public T? Redo()
    {
        if (!CanRedo) return Current;
        _undo.Push(Current!);
        Current = _redo.Pop();
        return Current;
    }
}
