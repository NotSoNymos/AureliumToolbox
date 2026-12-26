#if FERRITE_BROWSER
using System;

namespace Robust.Client.Graphics.Clyde;

// A shorter draw can use an existing upload's prefix. This never elides a draw,
// changes the texture order or caches the output of a material.
internal sealed class BrowserProducerBuffer(int capacity)
{
    private readonly byte[] _resident = new byte[capacity];
    private object? _owner;
    private int _length;

    public bool Matches(object owner, ReadOnlySpan<byte> bytes) =>
        ReferenceEquals(owner, _owner) && bytes.Length <= _length && bytes.SequenceEqual(_resident.AsSpan(0, bytes.Length));

    public void Uploaded(object owner, ReadOnlySpan<byte> bytes)
    {
        _owner = owner;
        _length = Math.Min(bytes.Length, _resident.Length);
        bytes[.._length].CopyTo(_resident);
    }
}
#endif
