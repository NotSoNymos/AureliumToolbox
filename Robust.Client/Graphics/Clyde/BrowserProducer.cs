#if FERRITE_BROWSER
using System;
using System.Runtime.InteropServices;

namespace Robust.Client.Graphics.Clyde;

// One pass through the exact input stream. A mismatch replaces the old key, never
// the old pixels: those become eligible again only after a completed render.
internal sealed class BrowserProducer(int capacity)
{
    private readonly byte[] _bytes = new byte[capacity];
    private int _length;
    private int _cursor;
    private bool _equal;
    private bool _valid;
    public bool Recording { get; private set; }
    public long Revision { get; private set; }
    public long SavedRevision { get; set; } = -1;
    public long SourceBinding { get; set; } = -1;
    private long _scratchBinding = -1;

    public bool CanResume(long binding) => _scratchBinding == binding && SavedRevision == Revision && _valid;

    public void SavePrefix(long binding)
    {
        if (!_valid || Recording) return;
        SavedRevision = Revision;
        _scratchBinding = binding;
    }

    public uint Frame { get; private set; }

    public void Begin(uint frame)
    {
        _equal = _valid && !Recording;
        Frame = frame;
        _cursor = 0;
        Recording = true;
        _valid = false;
    }

    public void Reject()
    {
        Recording = false;
        _valid = false;
        SavedRevision = SourceBinding = _scratchBinding = -1;
    }

    public void Value<T>(T value) where T : unmanaged =>
        Append(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref value, 1)));

    public void Block<T>(Span<T> data) where T : unmanaged => Block<T>((ReadOnlySpan<T>) data);

    public void Block<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        Value(data.Length);
        Append(MemoryMarshal.AsBytes(data));
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        if (!Recording) return;
        if (bytes.Length > _bytes.Length - _cursor)
        {
            Reject();
            return;
        }
        var slot = _bytes.AsSpan(_cursor, bytes.Length);
        _equal = _equal && _cursor + bytes.Length <= _length && slot.SequenceEqual(bytes);
        if (!_equal) bytes.CopyTo(slot);
        _cursor += bytes.Length;
    }

    public bool Finish()
    {
        if (!Recording) return false;
        Recording = false;
        _valid = true;
        _equal &= _length == _cursor;
        _length = _cursor;
        if (!_equal) Revision++;
        return _equal && Revision == SavedRevision;
    }
}
#endif
