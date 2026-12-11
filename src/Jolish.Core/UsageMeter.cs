using System.Globalization;

namespace Jolish.Core;

/// <summary>
/// Accumulates the AI credits reported for model calls (thread-safe; calls report from SDK threads).
/// The SDK reports cost in nano-AI units: 1 AIU = 1 AI credit = $0.01.
/// </summary>
internal sealed class UsageMeter
{
    private const double NanoPerCredit = 1_000_000_000;

    private readonly object _gate = new();
    private double _nanoAiu;
    private bool _incomplete;

    /// <summary>Raised on the reporting thread after each call.</summary>
    public event Action? Changed;

    public double Credits
    {
        get { lock (_gate) { return _nanoAiu / NanoPerCredit; } }
    }

    /// <summary>True when at least one call didn't report its full cost, so <see cref="Credits"/> is a lower bound.</summary>
    public bool Incomplete
    {
        get { lock (_gate) { return _incomplete; } }
    }

    public int Calls { get; private set; }

    public void Add(double? nanoAiu, bool complete)
    {
        lock (_gate)
        {
            _nanoAiu += nanoAiu ?? 0;
            _incomplete |= !complete || nanoAiu is null;
            Calls++;
        }

        Changed?.Invoke();
    }

    /// <summary>Two significant digits below 1 (0.0043, 0.086), two decimals above; "+" when it's a lower bound.</summary>
    public static string Format(double credits, bool incomplete)
    {
        var number = credits switch
        {
            0 => "0",
            < 0.001 => "<0.001",
            < 1 => credits.ToString("G2", CultureInfo.InvariantCulture),
            _ => credits.ToString("0.00", CultureInfo.InvariantCulture),
        };
        return $"{number}{(incomplete ? "+" : "")} credits";
    }
}
