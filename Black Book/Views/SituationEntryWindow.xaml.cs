// SituationEntryWindow.xaml.cs
using System;
using System.Linq;
using System.Windows;
using BlackBook.Models;

namespace BlackBook.Views;

public partial class SituationEntryWindow : Window {
	private readonly Guid situationId;
	private readonly bool isEditing;

	public SituationEntryWindow (Situation? situationToEdit = null) {
		InitializeComponent();
		Closed += (_, _) => EditorContents.Release(this);
		situationId = situationToEdit?.Id ?? Guid.NewGuid();
		isEditing = situationToEdit != null;
		if (situationToEdit != null) {
			Title = "Edit Situation";
			TitleBox.Text = situationToEdit.Title;
			StatusBox.SelectedIndex = (int)situationToEdit.Status;
			DescBox.Text = situationToEdit.Description;
		}
	}

	private void Cancel_Click (object sender, RoutedEventArgs e) {
		DialogResult = false;
		Close();
	}

	private async void Save_Click (object sender, RoutedEventArgs e) {
		var title = TitleBox.Text.Trim();

		if (string.IsNullOrWhiteSpace(title)) {
			MessageBox.Show("Situation title is required.", "Incomplete",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}

		if (title.Length > 37) {
			MessageBox.Show("Situation title cannot exceed 37 characters.",
				"Title Too Long",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}

		var status = (SituationStatus)StatusBox.SelectedIndex;
		var description = DescBox.Text.Trim();

		try {
			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			await SessionManager.CommitChangeAsync(draft => {
				var situation = draft.Situations.FirstOrDefault(item => item.Id == situationId);
				if (situation is null) {
					if (isEditing) throw new InvalidOperationException("This situation is no longer available.");
					situation = new Situation { Id = situationId };
					draft.Situations.Add(situation);
				}
				if (situation.Status != SituationStatus.DoneWith && status == SituationStatus.DoneWith) {
					situation.Closed = DateTime.UtcNow;
				}
				else if (situation.Status == SituationStatus.DoneWith && status != SituationStatus.DoneWith) {
					situation.Closed = null;
				}
				situation.Title = title;
				situation.Status = status;
				situation.Description = description;
			});
		}
		catch (Exception ex) {
			MessageBox.Show($"Failed to save data:\n{ex.Message}",
				"Error",
				MessageBoxButton.OK,
				MessageBoxImage.Error);
			return;
		}

		MessageBox.Show(isEditing
			? "Situation updated successfully."
			: "Situation added successfully.",
			"Saved",
			MessageBoxButton.OK,
			MessageBoxImage.Information);

		if (Owner is MainWindow mainWin) mainWin.SituationManagerView.RefreshGrouping();
		DialogResult = true;
	}

}
