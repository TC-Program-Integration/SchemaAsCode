using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Model
{
    /// <summary>
    /// A text in several languages, by language code (1033, 1036). Labels compare only on the
    /// languages the schema asks for: a third language set in the environment is left alone
    /// </summary>
    public sealed class Labels
    {
        private readonly SortedDictionary<int, string> texts = new SortedDictionary<int, string>();

        public static Labels Empty => new Labels();

        public IEnumerable<int> Languages => texts.Keys;

        public string this[int language]
        {
            get { return texts.TryGetValue(language, out var text) ? text : null; }
            set
            {
                if (value == null) texts.Remove(language);
                else texts[language] = value;
            }
        }

        public bool IsEmpty => texts.Count == 0;

        public static Labels Of(params KeyValuePair<int, string>[] items)
        {
            var labels = new Labels();
            foreach (var item in items) labels[item.Key] = item.Value;
            return labels;
        }

        /// <summary>
        /// True when every language of <paramref name="wanted"/> has the same text here. Null or
        /// empty wanted labels match anything: the schema doesn't set them
        /// </summary>
        public static bool Covers(Labels actual, Labels wanted)
        {
            if (wanted == null || wanted.IsEmpty) return true;
            return wanted.texts.All(w => (actual?[w.Key] ?? string.Empty) == w.Value);
        }

        public override string ToString() => string.Join(" / ", texts.Values);
    }
}
