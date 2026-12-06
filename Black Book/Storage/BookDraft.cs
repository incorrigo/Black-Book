using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using BlackBook.Models;

namespace BlackBook.Storage;

// Keep the original WPF-bound collections and objects alive when a saved draft is published.
internal sealed class BookDraft : IDisposable {
	public BlackBookContainer Data { get; }
	private readonly BlackBookContainer _live;
	private readonly Dictionary<object, object> _originals = new(ReferenceEqualityComparer.Instance);

	public BookDraft (BlackBookContainer live) {
		_live = live;
		var json = JsonSerializer.SerializeToUtf8Bytes(live);
		try {
			Data = JsonSerializer.Deserialize<BlackBookContainer>(json)!;
		} finally {
			CryptographicOperations.ZeroMemory(json);
		}

		Remember(live.Companies, Data.Companies);
		Remember(live.People, Data.People);
		Remember(live.Situations, Data.Situations);
		Remember(live.Objectives, Data.Objectives);
		Remember(live.Interactions, Data.Interactions);
		foreach (var (original, copy) in live.Objectives.Zip(Data.Objectives)) {
			if (original.RelatedCorrespondence is not null)
				Remember(original.RelatedCorrespondence, copy.RelatedCorrespondence);
		}
	}

	private void Remember<T> (ObservableCollection<T> live, ObservableCollection<T> copies) where T : class {
		for (int i = 0; i < copies.Count; i++)
			_originals.Add(copies[i], live[i]);
	}

	public void Publish () {
		CopyFields(Data, _live);
		PublishCollection(Data.Companies, _live.Companies);
		PublishCollection(Data.People, _live.People);
		PublishCollection(Data.Situations, _live.Situations);
		PublishCollection(Data.Objectives, _live.Objectives);
		PublishCollection(Data.Interactions, _live.Interactions);
	}

	public void Dispose () {
		_originals.Clear();
		// Newly published rows can belong to the live book. Release only the draft's collections.
		Data.Clear();
	}

	private void PublishCollection<T> (ObservableCollection<T> staged, ObservableCollection<T> live) where T : class {
		var retained = new HashSet<T>();
		for (int i = 0; i < staged.Count; i++) {
			if (_originals.TryGetValue(staged[i], out var original))
				retained.Add((T)original);
		}
		for (int i = live.Count - 1; i >= 0; i--) {
			if (!retained.Contains(live[i])) live.RemoveAt(i);
		}
		for (int i = 0; i < staged.Count; i++) {
			var copy = staged[i];
			if (!_originals.TryGetValue(copy, out var original)) {
				live.Insert(i, copy);
				continue;
			}
			var item = (T)original;
			if (!ReferenceEquals(live[i], item)) live.Move(live.IndexOf(item), i);
			CopyFields(copy, item);
			if (copy is Objective next && item is Objective current) {
				if (next.RelatedCorrespondence is null || current.RelatedCorrespondence is null)
					current.RelatedCorrespondence = next.RelatedCorrespondence!;
				else
					PublishCollection(next.RelatedCorrespondence, current.RelatedCorrespondence);
			}
		}
	}

	private static void CopyFields<T> (T source, T target) where T : class {
		foreach (var field in JsonSerializerOptions.Default.GetTypeInfo(typeof(T)).Properties) {
			if (field.Get is null || field.Set is null) continue;
			if (!field.PropertyType.IsValueType && field.PropertyType != typeof(string)) continue;
			var value = field.Get(source);
			if (!Equals(value, field.Get(target))) field.Set(target, value);
		}
	}
}
