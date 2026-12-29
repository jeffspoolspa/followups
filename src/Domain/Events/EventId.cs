namespace Domain.Events;

/// <summary>Version 7 ids that always increase, so events raised in the same millisecond still sort in the order they happened.</summary>
internal static class EventId
{
    private static readonly Lock Gate = new();
    private static long _last;

    public static Guid Next()
    {
        lock (Gate)
        {
            // Milliseconds, then a 12-bit counter that runs on into the next millisecond if it has to
            _last = Math.Max(_last + 1, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() << 12);
            Span<byte> id = stackalloc byte[16];
            Guid.NewGuid().TryWriteBytes(id, bigEndian: true, out _);
            var milliseconds = _last >> 12;
            for (var at = 5; at >= 0; at--, milliseconds >>= 8) id[at] = (byte)milliseconds;
            id[6] = (byte)(0x70 | (_last >> 8 & 0x0F));
            id[7] = (byte)_last;
            return new Guid(id, bigEndian: true);
        }
    }
}
