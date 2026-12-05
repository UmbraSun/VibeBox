using System.Globalization;

namespace Application.Common.Models;

/// <summary>
/// A change-feed position: a transaction id on a PostgreSQL timeline, sent to clients as "timeline.xid".
/// Transaction ids are only comparable within one timeline: a failover or a point-in-time restore starts
/// a new timeline and may reuse ids that the old one had handed out (SCALING.md, D10).
/// </summary>
public readonly record struct ChangeCursor(long Timeline, ulong Xid)
{
    public override string ToString() => $"{Timeline}.{Xid}";

    public static bool TryParse(string value, out ChangeCursor cursor)
    {
        cursor = default;
        var separator = value.IndexOf('.');

        if (separator <= 0 ||
            !long.TryParse(value.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var timeline) ||
            !ulong.TryParse(value.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var xid))
            return false;

        cursor = new ChangeCursor(timeline, xid);
        return true;
    }
}
