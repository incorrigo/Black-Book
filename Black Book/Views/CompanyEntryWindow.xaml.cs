// CompanyEntryWindow.xaml.cs
using System;
using System.Linq;
using System.Windows;
using BlackBook.Models;

namespace BlackBook.Views;

public partial class CompanyEntryWindow : Window {
	private readonly Guid companyId;
	private readonly bool isEditing;

	public CompanyEntryWindow (Company? companyToEdit = null) {
		InitializeComponent();
		Closed += (_, _) => EditorContents.Release(this);
		companyId = companyToEdit?.Id ?? Guid.NewGuid();
		isEditing = companyToEdit != null;
		if (companyToEdit != null) {
			Title = "Edit Company";
			NameBox.Text = companyToEdit.Name;
			AddrBox.Text = companyToEdit.Address;
			PhoneBox.Text = companyToEdit.PhoneNumber;
			WebsiteBox.Text = companyToEdit.Website;
			DescBox.Text = companyToEdit.Description;
		}
	}

	private void Cancel_Click (object sender, RoutedEventArgs e) {
		DialogResult = false;
		Close();
	}

	private async void Save_Click (object sender, RoutedEventArgs e) {
		if (string.IsNullOrWhiteSpace(NameBox.Text)) {
			MessageBox.Show("A company needs to have a name", "New Company",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}
		var name = NameBox.Text.Trim();
		var address = AddrBox.Text.Trim();
		var phone = PhoneBox.Text.Trim();
		var website = WebsiteBox.Text.Trim();
		var description = DescBox.Text.Trim();

		try {
			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			await SessionManager.CommitChangeAsync(draft => {
				var company = draft.Companies.FirstOrDefault(item => item.Id == companyId);
				if (company is null) {
					if (isEditing) throw new InvalidOperationException("This company is no longer available.");
					company = new Company { Id = companyId };
					draft.Companies.Add(company);
				}
				company.Name = name;
				company.Address = address;
				company.PhoneNumber = phone;
				company.Website = website;
				company.Description = description;
			});
		}
		catch (Exception ex) {
			MessageBox.Show($"Failed to save data:\n{ex.Message}",
				"Error", MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}
		MessageBox.Show(isEditing ? "The updated company details have been filed"
			: "Your new company has been filed",
			"Black Book", MessageBoxButton.OK, MessageBoxImage.None);
		DialogResult = true;
		Close();
	}
}
