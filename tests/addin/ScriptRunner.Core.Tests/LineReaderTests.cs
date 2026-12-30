using System.Text;
using ScriptRunner.Core.Protocol;

namespace ScriptRunner.Core.Tests;

public sealed class LineReaderTests
{
    private static LineReader Reader(string text, int max = 1024) => new(new MemoryStream(Encoding.UTF8.GetBytes(text)), max);

    [Fact]
    public async Task ReadsSeveralLinesThenEnd()
    {
        LineReader reader = Reader("one\ntwo\r\nthree");
        Assert.Equal("one", (await reader.ReadLineAsync(CancellationToken.None)).Line);
        Assert.Equal("two", (await reader.ReadLineAsync(CancellationToken.None)).Line);
        Assert.Equal("three", (await reader.ReadLineAsync(CancellationToken.None)).Line);
        Assert.Equal(LineReadStatus.EndOfStream, (await reader.ReadLineAsync(CancellationToken.None)).Status);
    }

    [Fact]
    public async Task ReadsLineLongerThanOneChunk()
    {
        string big = new('a', 200_000);
        LineReader reader = Reader(big + "\nnext\n", max: 300_000);
        Assert.Equal(big, (await reader.ReadLineAsync(CancellationToken.None)).Line);
        Assert.Equal("next", (await reader.ReadLineAsync(CancellationToken.None)).Line);
    }

    [Fact]
    public async Task RejectsLineOverLimit()
    {
        LineReader reader = Reader(new string('a', 2000) + "\n", max: 1000);
        Assert.Equal(LineReadStatus.TooLong, (await reader.ReadLineAsync(CancellationToken.None)).Status);
    }

    [Fact]
    public async Task AcceptsLineExactlyAtLimit()
    {
        LineReader reader = Reader(new string('a', 1000) + "\n", max: 1000);
        LineReadResult result = await reader.ReadLineAsync(CancellationToken.None);
        Assert.Equal(LineReadStatus.Line, result.Status);
        Assert.Equal(1000, result.Line!.Length);
    }

    [Fact]
    public async Task DecodesUtf8()
    {
        LineReader reader = Reader("Wand ÄÖÜ – 壁\n");
        Assert.Equal("Wand ÄÖÜ – 壁", (await reader.ReadLineAsync(CancellationToken.None)).Line);
    }
}
