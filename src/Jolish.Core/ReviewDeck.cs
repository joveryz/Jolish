namespace Jolish.Core;

/// <summary>
/// A simple flashcard pass (no spaced-repetition scheduling): shuffled cards; Again puts a card back at the end,
/// Got it and Mastered take it out of this pass.
/// </summary>
internal sealed class ReviewDeck
{
    private readonly LinkedList<ReviewEntry> _queue;

    public ReviewDeck(IEnumerable<ReviewEntry> entries, Random? random = null)
    {
        var rng = random ?? Random.Shared;
        var cards = entries.ToArray();
        rng.Shuffle(cards);
        _queue = new LinkedList<ReviewEntry>(cards);
        Total = cards.Length;
    }

    public int Total { get; }

    /// <summary>Cards taken out of this pass (Got it / Mastered).</summary>
    public int Done { get; private set; }

    public ReviewEntry? Current => _queue.First?.Value;

    public bool IsFinished => _queue.Count == 0;

    public void Again()
    {
        if (_queue.First is { } first)
        {
            _queue.RemoveFirst();
            _queue.AddLast(first);
        }
    }

    /// <summary>Got it / Mastered: take the current card out of this pass.</summary>
    public void Complete()
    {
        if (_queue.Count > 0)
        {
            _queue.RemoveFirst();
            Done++;
        }
    }
}
