// SituationManager.xaml.cs
using BlackBook.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace BlackBook.Views;

public partial class SituationManager : UserControl {
	public SituationManager () {
		InitializeComponent();
		DataContext = SessionManager.Data;

		// Filter out archived situations from the grouped view
		var cvs = (CollectionViewSource)Resources["GroupedSituations"];
		cvs.Filter += GroupedSituations_Filter;
	}

	private void GroupedSituations_Filter(object sender, FilterEventArgs e) {
		if (e.Item is Situation s) {
			e.Accepted = !s.IsArchived;
		}
	}

	public void SelectSituation (Situation situation) {
		SituationsList.SelectedItem = situation;
		if (SituationsList.SelectedItem != null) {
			SituationsList.ScrollIntoView(SituationsList.SelectedItem);
		}
	}

	private void SituationsList_MouseDoubleClick (object sender, MouseButtonEventArgs e) {
		if (SituationsList.SelectedItem is Situation situation) {
			var window = new SituationEntryWindow(situation);
			window.Owner = Window.GetWindow(this);
			bool? result = window.ShowDialog();
			if (result == true) {
				SituationsList.Items.Refresh();
				int idx = SituationsList.SelectedIndex;
				SituationsList.SelectedIndex = -1;
				SituationsList.SelectedIndex = idx;
			}
		}
	}

	private void EditSituation_Click (object sender, RoutedEventArgs e) {
		SituationsList_MouseDoubleClick(sender, null!);
	}

	public void RefreshGrouping () {
		CollectionViewSource.GetDefaultView(SituationsList.ItemsSource).Refresh();
	}


	private async void DeleteSituation_Click (object sender, RoutedEventArgs e) {
		if (SituationsList.SelectedItem is Situation situation) {
			// Confirm deletion, warn if correspondence exists
			var relatedCount = SessionManager.Data!.Interactions.Count(i => i.SituationId == situation.Id);
			if (relatedCount > 0) {
				var confirm = MessageBox.Show(
					$"You have {relatedCount} item(s) of correspondence in {situation.Title}\r\n" +
					$"\r\nPermanently delete this case file?",
					"Black Book", MessageBoxButton.YesNo, MessageBoxImage.None);
				if (confirm != MessageBoxResult.Yes) return;
			}
			else {
				var confirm = MessageBox.Show($"Situation file: {situation.Title}\r\n" +
					$"\r\nDo you want to delete this situation?",
					"Delete Situation", MessageBoxButton.YesNo, MessageBoxImage.Question);
				if (confirm != MessageBoxResult.Yes) return;
			}
			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			try {
				await SessionManager.CommitChangeAsync(staged => {
					var target = staged.Situations.First(s => s.Id == situation.Id);
					foreach (var interaction in staged.Interactions.Where(i => i.SituationId == target.Id).ToList()) {
						staged.Interactions.Remove(interaction);
					}
					staged.Situations.Remove(target);
				});
			}
			catch (System.Exception ex) {
				MessageBox.Show($"Failed to save data:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
				return;
			}
			MessageBox.Show("Situation file has been deleted", "Black Book", MessageBoxButton.OK, MessageBoxImage.None);
		}
	}

	private void EditCorrespondence_Click (object sender, RoutedEventArgs e) {
		if (HistoryList.SelectedItem is Interaction selectedInteraction) {
			var window = new CorrespondenceEditor(selectedInteraction, SessionManager.Data!);
			window.Owner = Window.GetWindow(this);
			bool? result = window.ShowDialog();

			if (result == true) {
				selectedInteraction.Person?.NotifyListsChanged();

				if (selectedInteraction.SituationId.HasValue) {
					var situation = SessionManager.Data.Situations.FirstOrDefault(s => s.Id == selectedInteraction.SituationId.Value);
					situation?.NotifyListsChanged();
				}

				CollectionViewSource.GetDefaultView(HistoryList.ItemsSource).Refresh();
			}
		}
	}



	private async void DeleteCorrespondence_Click (object sender, RoutedEventArgs e) {
		if (HistoryList.SelectedItem is Interaction interaction) {
			var confirm = MessageBox.Show(
				"There ain't no recycle bin goin on here\r\n" +
				"\r\nDo you want to delete this entry?",
				"Black Book",
				MessageBoxButton.YesNo,
				MessageBoxImage.Warning);

			if (confirm != MessageBoxResult.Yes) return;

			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			try {
				await SessionManager.CommitChangeAsync(staged => {
					staged.Interactions.Remove(staged.Interactions.First(i => i.Id == interaction.Id));
				});
			}
			catch (Exception ex) {
				MessageBox.Show($"Failed to delete correspondence:\n{ex.Message}",
					"Error", MessageBoxButton.OK, MessageBoxImage.Error);
				return;
			}

			interaction.Person?.NotifyListsChanged();
			if (interaction.SituationId.HasValue) {
				var situation = SessionManager.Data!.Situations.FirstOrDefault(s => s.Id == interaction.SituationId.Value);
				situation?.NotifyListsChanged();
			}
			CollectionViewSource.GetDefaultView(HistoryList.ItemsSource)?.Refresh();
			MessageBox.Show("This record has been deleted",
				"Black Book", MessageBoxButton.OK, MessageBoxImage.None);
		}
	}



	private void AddCorrespondence_Click (object sender, RoutedEventArgs e) {
		if (SituationsList.SelectedItem is Situation situation) {
			var window = new CorrespondenceEntryWindow();
			window.Owner = Window.GetWindow(this);
			window.PrefillSituation(situation);
			window.ShowDialog();
		}
	}

	private void ReplyToSelected_Click (object sender, RoutedEventArgs e) {
		if (HistoryList.SelectedItem is Interaction interaction) {
			// Open correspondence window pre-filled as a response
			var window = new CorrespondenceEntryWindow();
			window.Owner = Window.GetWindow(this);
			window.PrefillForReply(interaction);
			window.ShowDialog();
		}
	}

	private async void ArchiveSituation_Click(object sender, RoutedEventArgs e) {
		if (SituationsList.SelectedItem is Situation situation) {
			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			try {
				await SessionManager.CommitChangeAsync(staged => staged.Situations.First(s => s.Id == situation.Id).IsArchived = true);
			}
			catch (System.Exception ex) {
				MessageBox.Show($"Failed to save data:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
				return;
			}
			RefreshGrouping();
		}
	}

	private void OpenSituationArchive_Click(object sender, RoutedEventArgs e) {
		var dlg = new ArchiveDialog(ArchiveDialog.ArchiveKind.Situations) { Owner = Window.GetWindow(this) };
		dlg.ShowDialog();
		RefreshGrouping();
	}

	private void PeopleListInSituation_MouseDoubleClick (object sender, MouseButtonEventArgs e) {
		if (PeopleListInSituation.SelectedItem is Person person) {
			var mainWin = (MainWindow)Window.GetWindow(this);
			mainWin.PeopleManagerView.SelectPerson(person);
			mainWin.MainTabControl.SelectedIndex = 0;
		}
	}

	private void HistoryList_MouseDoubleClick (object sender, MouseButtonEventArgs e) {
		if (HistoryList.SelectedItem is Interaction interaction) {
			var reader = new InteractionReader(interaction, SessionManager.Data!);
			reader.Owner = Window.GetWindow(this);
			reader.ShowDialog();
		}
	}

}

public static class Extensions {
	public static void Let<T> (this T? item, Action<T> action) where T : struct {
		if (item.HasValue) action(item.Value);
	}
}
