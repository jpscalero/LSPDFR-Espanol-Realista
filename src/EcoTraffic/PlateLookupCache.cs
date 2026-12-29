using System;
using System.Collections.Generic;

namespace EcoCore.Resources.EcoTraffic
{
    /// <summary>Bounded least-recently-used cache, including negative lookup results.</summary>
    public sealed class PlateLookupCache<T>
    {
        private sealed class Entry { public string Key; public T Value; public DateTime Expires; }
        private readonly int _capacity;
        private readonly Dictionary<string, LinkedListNode<Entry>> _index =
            new Dictionary<string, LinkedListNode<Entry>>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<Entry> _order = new LinkedList<Entry>();
        public PlateLookupCache(int capacity) { _capacity=Math.Max(1,capacity); }
        public bool TryGet(string key,DateTime now,out T value)
        {
            LinkedListNode<Entry> node;
            if (_index.TryGetValue(key,out node))
            {
                if (now<node.Value.Expires)
                {
                    _order.Remove(node); _order.AddLast(node); value=node.Value.Value; return true;
                }
                _order.Remove(node); _index.Remove(key);
            }
            value=default(T); return false;
        }
        public void Put(string key,T value,DateTime expires)
        {
            LinkedListNode<Entry> node;
            if (_index.TryGetValue(key,out node)) { _order.Remove(node); _index.Remove(key); }
            _index[key]=_order.AddLast(new Entry { Key=key, Value=value, Expires=expires });
            while (_index.Count>_capacity) { _index.Remove(_order.First.Value.Key); _order.RemoveFirst(); }
        }
        public void Clear() { _index.Clear(); _order.Clear(); }
    }
}
