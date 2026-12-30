using System.Buffers;
using System.Text;

namespace ScriptRunner.Core.Protocol;

/// <summary>Reads newline-delimited UTF-8 lines from a stream with a hard size limit.</summary>
public sealed class LineReader
{
    private const int ChunkSize = 64 * 1024;
    private readonly Stream _stream;
    private readonly int _maxLineBytes;
    private readonly byte[] _buffer = new byte[ChunkSize];
    private readonly ArrayBufferWriter<byte> _line = new();
    private int _start;
    private int _end;

    /// <summary>Initializes a new instance of the <see cref="LineReader"/> class.</summary>
    /// <param name="stream">The stream to read.</param>
    /// <param name="maxLineBytes">The largest accepted line, in bytes, excluding the newline.</param>
    public LineReader(Stream stream, int maxLineBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLineBytes);
        _stream = stream;
        _maxLineBytes = maxLineBytes;
    }

    /// <summary>Reads the next line.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The line, end of stream, or too long.</returns>
    public async Task<LineReadResult> ReadLineAsync(CancellationToken cancellationToken)
    {
        _line.Clear();
        while (true)
        {
            int newline = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
            int take = (newline >= 0 ? newline : _end) - _start;
            if (_line.WrittenCount + take > _maxLineBytes)
            {
                return new LineReadResult(LineReadStatus.TooLong, null);
            }

            _line.Write(_buffer.AsSpan(_start, take));
            if (newline >= 0)
            {
                _start = newline + 1;
                return new LineReadResult(LineReadStatus.Line, Decode());
            }

            _start = 0;
            _end = await _stream.ReadAsync(_buffer.AsMemory(0, ChunkSize), cancellationToken).ConfigureAwait(false);
            if (_end == 0)
            {
                return _line.WrittenCount == 0
                    ? new LineReadResult(LineReadStatus.EndOfStream, null)
                    : new LineReadResult(LineReadStatus.Line, Decode());
            }
        }
    }

    private string Decode()
    {
        ReadOnlySpan<byte> bytes = _line.WrittenSpan;
        if (bytes.Length > 0 && bytes[^1] == (byte)'\r')
        {
            bytes = bytes[..^1];
        }

        return Encoding.UTF8.GetString(bytes);
    }
}
