using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AIToolkit {

    //Per-agent memory shared by every node in its tree.
    public class Blackboard {
        //key, old value (null if new), new value (null if removed)
        public event Action<string, object, object> Changed;

        private readonly Dictionary<string, object> m_values = new Dictionary<string, object>();

        public int Count => m_values.Count;
        public IEnumerable<string> Keys => m_values.Keys;

        public bool Has(string key) => key != null && m_values.ContainsKey(key);

        public object GetRaw(string key) => key != null && m_values.TryGetValue(key, out object v) ? v : null;

        public T Get<T>(string key, T fallback = default) {
            return TryGet(key, out T value) ? value : fallback;
        }

        public bool TryGet<T>(string key, out T value) {
            if (key != null && m_values.TryGetValue(key, out object raw) && raw is T typed) {
                value = typed;
                return true;
            }
            value = default;
            return false;
        }

        public void Set<T>(string key, T value) {
            if (string.IsNullOrEmpty(key)) return;

            m_values.TryGetValue(key, out object old);
            object boxed = value;
            if (Equals(old, boxed) && m_values.ContainsKey(key)) return;

            m_values[key] = boxed;
            Changed?.Invoke(key, old, boxed);
        }

        public bool Remove(string key) {
            if (key == null || !m_values.TryGetValue(key, out object old)) return false;
            m_values.Remove(key);
            Changed?.Invoke(key, old, null);
            return true;
        }

        public string[] Snapshot() {
            var keys = new List<string>(m_values.Keys);
            keys.Sort(StringComparer.Ordinal);
            var result = new string[keys.Count];
            for (int i = 0; i < keys.Count; i++) result[i] = keys[i] + " = " + Format(m_values[keys[i]]);
            return result;
        }

        public static string Format(object value) {
            switch (value) {
                case null: return "null";
                case Vector3 v: return $"({v.x:0.0}, {v.y:0.0}, {v.z:0.0})";
                case float f: return f.ToString("0.###", CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                case Object o: return o != null ? o.name : "<missing>";
                default: return value.ToString();
            }
        }
    }
}
