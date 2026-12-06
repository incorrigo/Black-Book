// CorrespondenceEntryWindow.xaml.cs
using BlackBook.Models;
using BlackBook.Storage;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace BlackBook.Views;

public partial class CorrespondenceEntryWindow : Window {
	private readonly Guid _entryId = Guid.NewGuid();
	private BlackBookContainer data => (BlackBookContainer)DataContext;
	private ObservableCollection<Person> people => data.People;
	private ObservableCollection<Company> companies => data.Companies;
	private ObservableCollection<Situation> situations => data.Situations;
	private ObservableCollection<Interaction> interactions => data.Interactions;

	public CorrespondenceEntryWindow () {
		InitializeComponent();
		DataContext = SessionManager.Data;
		TimestampText.Text = DateTime.Now.ToString("yyyy-MM-dd [dddd] - HH:mm");
		PersonComboBox.SelectionChanged += PersonComboBox_SelectionChanged;
		PersonComboBox.LostFocus += PersonComboBox_LostFocus;
		Closed += (_, _) => {
			PersonComboBox.SelectionChanged -= PersonComboBox_SelectionChanged;
			PersonComboBox.LostFocus -= PersonComboBox_LostFocus;
			HistoryList.SelectionChanged -= HistoryList_SelectionChanged;
			HistoryList.ItemsSource = null;
			EditorContents.Release(this);
		};
		// Pre-load history if person field already has content
		LoadInteractionHistory();
	}

	private void LoadInteractionHistory () {
		var name = PersonComboBox.Text.Trim();
		if (PersonComboBox.SelectedItem is Person selectedPerson) {
			// Show interactions involving this person (by Id)
			var relevant = interactions.Where(i => i.PersonId == selectedPerson.Id)
				.OrderByDescending(i => i.Timestamp)
				.ToList();
			HistoryList.ItemsSource = relevant;
		}
		else if (!string.IsNullOrWhiteSpace(name)) {
			// If a name is typed (not selected from list), find matching person
			var relevant = interactions.Where(i => {
				var p = people.FirstOrDefault(p => p.Id == i.PersonId);
				return p != null && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
			})
				.OrderByDescending(i => i.Timestamp)
				.ToList();
			HistoryList.ItemsSource = relevant;
		}
		else {
			HistoryList.ItemsSource = null;
		}
	}

	private void PersonComboBox_SelectionChanged (object sender, SelectionChangedEventArgs e) {
		if (PersonComboBox.SelectedItem is Person person) {
			// When an existing person is selected, fill related fields
			CompanyComboBox.Text = companies.FirstOrDefault(c => c.Id == person.CompanyId)?.Name ?? string.Empty;
			RelationshipComboBox.SelectedIndex = (int)person.Relationship;
			LoadInteractionHistory();
		}
	}

	private void PersonComboBox_LostFocus (object sender, RoutedEventArgs e) {
		if (!string.IsNullOrWhiteSpace(PersonComboBox.Text) && PersonComboBox.SelectedItem == null) {
			// If user typed a name exactly matching an existing person, auto-select their relationship/company
			var person = people.FirstOrDefault(p => p.Name.Equals(PersonComboBox.Text.Trim(), StringComparison.OrdinalIgnoreCase));
			if (person != null) {
				RelationshipComboBox.SelectedIndex = (int)person.Relationship;
				CompanyComboBox.Text = companies.FirstOrDefault(c => c.Id == person.CompanyId)?.Name ?? CompanyComboBox.Text;
			}
			else {
				RelationshipComboBox.SelectedIndex = 0;
			}
		}
		LoadInteractionHistory();
	}

	private void HistoryList_SelectionChanged (object sender, SelectionChangedEventArgs e) {

		ReplyButton.IsEnabled = HistoryList.SelectedItem != null;
		if (HistoryList.SelectedItem is not Interaction selected) {
			return;
		}
		// Populate form fields with the selected past interaction's data for viewing
		var person = people.FirstOrDefault(p => p.Id == selected.PersonId);
		var company = companies.FirstOrDefault(c => c.Id == selected.CompanyId);
		var situation = situations.FirstOrDefault(s => s.Id == selected.SituationId);

		PersonComboBox.Text = person?.Name ?? "";
		CompanyComboBox.Text = company?.Name ?? "";
		NotesTextBox.Text = selected.Notes ?? "";
		DirectionComboBox.SelectedIndex = (int)selected.Direction;
		InteractionTypeComboBox.SelectedIndex = (int)selected.Type;
		RelationshipComboBox.SelectedIndex = person is not null ? (int)person.Relationship : 0;
		SituationComboBox.Text = situation?.Title ?? "";

		// Make form read-only to avoid editing historical entry
		SetFormReadonly(true);
	}

	private void Cancel_Click (object sender, RoutedEventArgs e) {
		Close();
	}

	private async void Save_Click (object sender, RoutedEventArgs e) {
		if (string.IsNullOrWhiteSpace(PersonComboBox.Text) || string.IsNullOrWhiteSpace(NotesTextBox.Text)) {
			MessageBox.Show(
				"You need to give a name and notes about the encounter\r\n" +
				"\r\nAnything that doesn't exist will be created for you. Just type it in ...",
				"Black Book",
				MessageBoxButton.OK,
				MessageBoxImage.Information);
			return;
		}

		using var submission = PendingSubmission.TryBegin(this);
		if (submission is null) return;

		var personName = PersonComboBox.Text.Trim();
		var companyName = CompanyComboBox.Text.Trim();
		var situationTitle = SituationComboBox.Text.Trim();
		var objectiveTitle = ObjectiveComboBox.Text.Trim();
		var selectedPersonId = (PersonComboBox.SelectedItem as Person)?.Id;
		var selectedCompanyId = (CompanyComboBox.SelectedItem as Company)?.Id;
		var selectedSituationId = (SituationComboBox.SelectedItem as Situation)?.Id;
		var selectedObjectiveId = (ObjectiveComboBox.SelectedItem as Objective)?.Id;
		var relationship = (RelationshipType)RelationshipComboBox.SelectedIndex;
		var direction = (InteractionDirection)DirectionComboBox.SelectedIndex;
		var type = (InteractionType)InteractionTypeComboBox.SelectedIndex;
		var notes = NotesTextBox.Text.Trim();
		var timestamp = DateTime.UtcNow;

		try {
			await SessionManager.CommitChangeAsync(draft => {
				var situation = FindOrAdd(draft.Situations, selectedSituationId,
					situationTitle.Length == 0 ? "AdHoc" : situationTitle, s => s.Id, s => s.Title,
					() => situationTitle.Length == 0
						? new Situation { Title = "Untitled Situation", Status = SituationStatus.New, Description = "No description specified" }
						: new Situation { Title = situationTitle, Status = SituationStatus.New });
				var objective = objectiveTitle.Length == 0 ? null : FindOrAdd(draft.Objectives, selectedObjectiveId,
					objectiveTitle, o => o.Id, o => o.Title,
					() => new Objective { Title = objectiveTitle, SituationId = situation.Id, Created = timestamp });
				var person = FindOrAdd(draft.People, selectedPersonId, personName, p => p.Id, p => p.Name,
					() => new Person { Name = personName });
				var company = companyName.Length == 0 ? null : FindOrAdd(draft.Companies, selectedCompanyId,
					companyName, c => c.Id, c => c.Name, () => new Company { Name = companyName });

				person.Relationship = relationship;
				person.CompanyId = company?.Id;
				draft.Interactions.Add(new Interaction {
					Id = _entryId,
					PersonId = person.Id,
					CompanyId = company?.Id,
					SituationId = situation.Id,
					ObjectiveId = objective?.Id,
					Direction = direction,
					Type = type,
					Notes = notes,
					Timestamp = timestamp
				});
			});
		}
		catch (Exception ex) {
			MessageBox.Show($"Failed to save data:\n{ex.Message}",
				"Error", MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}

		var saved = interactions.First(i => i.Id == _entryId);
		CollectionViewSource.GetDefaultView(situations).Refresh();
		CollectionViewSource.GetDefaultView(interactions).Refresh();
		people.FirstOrDefault(p => p.Id == saved.PersonId)?.NotifyListsChanged();
		companies.FirstOrDefault(c => c.Id == saved.CompanyId)?.NotifyListsChanged();
		situations.FirstOrDefault(s => s.Id == saved.SituationId)?.NotifyListsChanged();
		data.Objectives.FirstOrDefault(o => o.Id == saved.ObjectiveId)?.NotifyListsChanged();

		MessageBox.Show("Your correspondence has been filed", "Black Book",
			MessageBoxButton.OK, MessageBoxImage.Information);

		submission.Dispose();
		DialogResult = true;
		Close();
	}


	private static T FindOrAdd<T> (ObservableCollection<T> records, Guid? selectedId, string name,
		Func<T, Guid> getId, Func<T, string> getName, Func<T> create) where T : class {
		var matching = records.Where(item => string.Equals(getName(item), name, StringComparison.OrdinalIgnoreCase));
		var existing = matching.FirstOrDefault(item => getId(item) == selectedId) ?? matching.FirstOrDefault();
		if (existing != null) return existing;

		var record = create();
		records.Add(record);
		return record;
	}

	private void ReplyToSelected_Click (object sender, RoutedEventArgs e) {
		if (HistoryList.SelectedItem is not Interaction selected) {
			return;
		}
		// Prepare form to enter a response to the selected interaction
		var person = people.FirstOrDefault(p => p.Id == selected.PersonId);
		var company = companies.FirstOrDefault(c => c.Id == selected.CompanyId);
		var situation = situations.FirstOrDefault(s => s.Id == selected.SituationId);
		if (person == null || company == null) {
			return;
		}
		PersonComboBox.Text = person.Name;
		CompanyComboBox.Text = company.Name;
		RelationshipComboBox.SelectedIndex = (int)person.Relationship;
		// Set opposite direction for reply (incoming <-> outgoing, mutual -> outgoing by default)
		DirectionComboBox.SelectedIndex = selected.Direction == InteractionDirection.Incoming
			? (int)InteractionDirection.Outgoing
			: (int)InteractionDirection.Incoming;
		if (selected.Direction == InteractionDirection.Mutual) {
			DirectionComboBox.SelectedIndex = (int)InteractionDirection.Outgoing;
		}
		InteractionTypeComboBox.SelectedIndex = (int)selected.Type;
		SituationComboBox.Text = situation?.Title ?? "";
		NotesTextBox.Text = "";
		// Enable form for new entry
		SetFormReadonly(false);
		// Clear selection to avoid confusion
		HistoryList.SelectedItem = null;
	}

	private void SetFormReadonly (bool isReadonly) {
		PersonComboBox.IsEnabled = !isReadonly;
		CompanyComboBox.IsEnabled = !isReadonly;
		NotesTextBox.IsReadOnly = isReadonly;
		SituationComboBox.IsEnabled = !isReadonly;
		DirectionComboBox.IsEnabled = !isReadonly;
		InteractionTypeComboBox.IsEnabled = !isReadonly;
		RelationshipComboBox.IsEnabled = !isReadonly;
		SaveButton.IsEnabled = !isReadonly;
	}

	// Helper methods to prefill data for new interactions/replies:

	public void PrefillPerson (Person person) {
		// Select the person to auto-fill their details
		PersonComboBox.SelectedItem = person;
	}

	public void PrefillSituation (Situation situation) {
		SituationComboBox.SelectedItem = situation;
	}

	public void PrefillCompany (Company company) {
		CompanyComboBox.SelectedItem = company;
	}

	public void PrefillForReply (Interaction selected) {

		// Load the contact and situation information for quick response control
		var person = people.FirstOrDefault(p => p.Id == selected.PersonId);
		var company = companies.FirstOrDefault(c => c.Id == selected.CompanyId);
		var situation = situations.FirstOrDefault(s => s.Id == selected.SituationId);

		PersonComboBox.Text = person?.Name ?? "";
		CompanyComboBox.Text = company?.Name ?? "";
		RelationshipComboBox.SelectedIndex = person != null ? (int)person.Relationship : 0;
		SituationComboBox.Text = situation?.Title ?? "";

		// Reverses the direction from Incoming --> Outgoing / Outgoing --> Incoming
		DirectionComboBox.SelectedIndex = selected.Direction == InteractionDirection.Incoming
			? (int)InteractionDirection.Outgoing
			: selected.Direction == InteractionDirection.Outgoing
				? (int)InteractionDirection.Incoming
				: (int)InteractionDirection.Outgoing;

		// Match the correspondence type to bounce FAO
		InteractionTypeComboBox.SelectedIndex = (int)selected.Type;
		NotesTextBox.Text = "";

		SetFormReadonly(false);
		HistoryList.SelectedItem = null;

		// Loads recent interactions with person / switch straight to write-up interaction notes
		LoadInteractionHistory();
		NotesTextBox.Focus();
	}

}
