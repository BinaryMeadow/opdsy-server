namespace Opdsy.Server.Admin.Voices.Speech;

internal sealed class SpeechCache(int maxEntries, long maxBytes)
{
    private readonly Lock gate = new();
    private readonly Dictionary<(string Pack, string Voice, string Text), LinkedListNode<Entry>> entries = [];
    private readonly LinkedList<Entry> order = new();
    private long totalBytes;

    public int Count
    {
        get
        {
            lock (gate)
            {
                return entries.Count;
            }
        }
    }

    public byte[]? Get(string pack, string voice, string text)
    {
        lock (gate)
        {
            if (!entries.TryGetValue((pack, voice, text), out var node))
            {
                return null;
            }

            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Wav;
        }
    }

    public void Add(string pack, string voice, string text, byte[] wav)
    {
        if (wav.Length > maxBytes)
        {
            return;
        }

        lock (gate)
        {
            Remove((pack, voice, text));
            entries[(pack, voice, text)] = order.AddFirst(new Entry((pack, voice, text), wav));
            totalBytes += wav.Length;
            while (entries.Count > maxEntries || totalBytes > maxBytes)
            {
                Remove(order.Last!.Value.Key);
            }
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            entries.Clear();
            order.Clear();
            totalBytes = 0;
        }
    }

    private void Remove((string Pack, string Voice, string Text) key)
    {
        if (entries.Remove(key, out var node))
        {
            order.Remove(node);
            totalBytes -= node.Value.Wav.Length;
        }
    }

    private sealed record Entry((string Pack, string Voice, string Text) Key, byte[] Wav);
}
