// PersonEntryWindow.xaml.cs
using System;
using System.Linq;
using System.Windows;
using BlackBook.Models;

namespace BlackBook.Views;

public partial class PersonEntryWindow : Window {
	private readonly Guid personId;
	private readonly bool isEditing;
	private string? pendingCompanyName;
	private Guid pendingCompanyId;

	public PersonEntryWindow (Person? personToEdit = null) {
		InitializeComponent();
		Closed += (_, _) => {
			pendingCompanyName = null;
			EditorContents.Release(this);
		};
		personId = personToEdit?.Id ?? Guid.NewGuid();
		isEditing = personToEdit != null;
		var data = SessionManager.Data!;
		DataContext = data;
		if (personToEdit != null) {
			Title = "Edit Person";
			NameBox.Text = personToEdit.Name;
			EmailBox.Text = personToEdit.Email;
			PhoneBox.Text = personToEdit.PhoneNumber;
			var company = data.Companies.FirstOrDefault(c => c.Id == personToEdit.CompanyId);
			CompanyBox.SelectedItem = company;
			CompanyBox.Text = company?.Name ?? string.Empty;
			RelationBox.SelectedIndex = (int)personToEdit.Relationship;
			PositionBox.Text = personToEdit.Position;
			NotesBox.Text = personToEdit.Notes;
		}
	}

	private void Cancel_Click (object sender, RoutedEventArgs e) {
		DialogResult = false;
		Close();
	}

	private async void Save_Click (object sender, RoutedEventArgs e) {
		if (string.IsNullOrWhiteSpace(NameBox.Text)) {
			MessageBox.Show("You must give the person a name", "Black Book",
				MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}
		var name = NameBox.Text.Trim();
		var email = EmailBox.Text.Trim();
		var phone = PhoneBox.Text.Trim();
		var companyName = CompanyBox.Text?.Trim() ?? string.Empty;
		var selectedCompany = CompanyBox.SelectedItem as Company;
		var companyId = string.Equals(selectedCompany?.Name, companyName, StringComparison.OrdinalIgnoreCase)
			? selectedCompany?.Id : null;
		if (!string.Equals(pendingCompanyName, companyName, StringComparison.OrdinalIgnoreCase)) {
			pendingCompanyName = companyName;
			pendingCompanyId = Guid.NewGuid();
		}
		var relationship = (RelationshipType)RelationBox.SelectedIndex;
		var position = PositionBox.Text.Trim();
		var notes = NotesBox.Text.Trim();

		try {
			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			await SessionManager.CommitChangeAsync(draft => {
				Company? company = null;
				if (companyName.Length > 0) {
					company = companyId.HasValue
						? draft.Companies.First(c => c.Id == companyId.Value)
						: draft.Companies.FirstOrDefault(c => string.Equals(c.Name, companyName, StringComparison.OrdinalIgnoreCase));
					if (company is null) {
						company = new Company { Id = pendingCompanyId, Name = companyName };
						draft.Companies.Add(company);
					}
				}

				var person = draft.People.FirstOrDefault(item => item.Id == personId);
				if (person is null) {
					if (isEditing) throw new InvalidOperationException("This contact is no longer available.");
					person = new Person { Id = personId };
					draft.People.Add(person);
				}
				person.Name = name;
				person.Email = email;
				person.PhoneNumber = phone;
				person.CompanyId = company?.Id;
				person.Relationship = relationship;
				person.Position = position;
				person.Notes = notes;
			});
		}
		catch (System.Exception ex) {
			MessageBox.Show($"Failed to save data:\n{ex.Message}", "Error",
				MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}
		MessageBox.Show(isEditing ? $"Your details for {name} have been updated"
			: $"New contact '{name}' has been filed",
			"Black Book", MessageBoxButton.OK, MessageBoxImage.Information);
		DialogResult = true;
		Close();
	}

	/// <summary>Pre-fill the Company field for a new person.</summary>
	public void PrefillCompany (string companyName) {
		CompanyBox.Text = companyName;
	}
}
