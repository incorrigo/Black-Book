using BlackBook.Models;
using System.Collections;
using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;

namespace BlackBook.Storage;

public class BlackBookContainer {
	public ObservableCollection<Person> People { get; set; } = new();               // contacts
	public ObservableCollection<Company> Companies { get; set; } = new();           // organisations
	public ObservableCollection<Interaction> Interactions { get; set; } = new();    // correspondence
	public ObservableCollection<Situation> Situations { get; set; } = new();        // situations
	public ObservableCollection<Objective> Objectives { get; set; } = new();        // things to do

	public DateTime Created { get; set; } = DateTime.UtcNow;
	public DateTime LastOpened { get; set; } = DateTime.UtcNow;
	public int AccessCount { get; set; } = 0;
	public string Version { get; set; } = "1.0.0";

	public void Clear () {
		Exception? notificationError = null;
		foreach (IList records in new IList[] { People, Companies, Interactions, Situations, Objectives }) {
			try {
				records.Clear();
			} catch (Exception ex) {
				// One failing view must not keep the other collections alive.
				notificationError ??= ex;
			}
		}
		if (notificationError is not null) ExceptionDispatchInfo.Throw(notificationError);
	}
}
