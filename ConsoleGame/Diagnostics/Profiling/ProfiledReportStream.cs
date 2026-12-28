namespace ConsoleGame.Diagnostics.Profiling;

// Observes synchronous report writes and flushes without modifying buffering behavior.
// StreamWriter manages buffering and explicit flush checkpoints.
// The caller retains ownership of the underlying stream.
public sealed class ProfiledReportStream(Stream inner) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }

    public override void Flush()
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ReportFlush);
        inner.Flush();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ReportWrite);
        inner.Write(buffer, offset, count);
        DiagnosticProfiler.Add(ProfileCount.ReportBytesWritten, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ReportWrite);
        inner.Write(buffer);
        DiagnosticProfiler.Add(ProfileCount.ReportBytesWritten, buffer.Length);
    }

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);
}