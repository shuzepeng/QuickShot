using QuickShot.Core;
using Xunit;

namespace QuickShot.Tests;

public class UndoRedoTests
{
    [Fact]
    public void PushUndoRedo()
    {
        var s = new SnapshotStack<List<int>>();
        s.Reset(new List<int>());
        s.Push(new List<int> { 1 });
        s.Push(new List<int> { 1, 2 });
        s.Push(new List<int> { 1, 2, 3 });
        Assert.Equal(3, s.Current!.Count);
        Assert.Equal(2, s.Undo()!.Count);
        Assert.Single(s.Undo()!);
        Assert.Empty(s.Undo()!);
        Assert.False(s.CanUndo);
        Assert.Single(s.Redo()!);
        Assert.Equal(2, s.Redo()!.Count);
        Assert.Equal(3, s.Redo()!.Count);
        Assert.False(s.CanRedo);
    }

    [Fact]
    public void NewPush_ClearsRedo()
    {
        var s = new SnapshotStack<List<int>>();
        s.Reset(new List<int>());
        s.Push(new List<int> { 1 });
        s.Push(new List<int> { 1, 2 });
        s.Undo();
        Assert.True(s.CanRedo);
        s.Push(new List<int> { 1, 9 });
        Assert.False(s.CanRedo);
        Assert.Equal(9, s.Current![1]);
    }
}
