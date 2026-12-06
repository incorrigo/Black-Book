using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BlackBook.Models;
using BlackBook.Storage;

namespace BlackBook.Views;

public partial class ArchiveDialog : Window {
	public enum ArchiveKind { Objectives, Situations }

	private readonly ArchiveKind _kind;
	private readonly BlackBookContainer _data;
	private readonly ListCollectionView _view;
	private bool _restoreInProgress;

	public ArchiveDialog(ArchiveKind kind) {
		InitializeComponent();
		_kind = kind;
		_data = SessionManager.Data!;

		if (_kind == ArchiveKind.Objectives) {
			Title = "Objective archive";
			HeaderText.Text = "Archived objectives";
			var cvs = new CollectionViewSource { Source = _data.Objectives };
			_view = (ListCollectionView)cvs.View;
			_view.Filter = o => o is Objective obj && obj.IsArchived;
			ArchiveList.ItemsSource = _view;
		} else {
			Title = "Situation archive";
			HeaderText.Text = "Archived situations";
			var cvs = new CollectionViewSource { Source = _data.Situations };
			_view = (ListCollectionView)cvs.View;
			_view.Filter = o => o is Situation s && s.IsArchived;
			ArchiveList.ItemsSource = _view;
		}
	}

	private async void RestoreButton_Click(object sender, RoutedEventArgs e) {
		await RestoreSelectedAsync();
	}

	private async void ArchiveList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) {
		if (_kind == ArchiveKind.Objectives && ArchiveList.SelectedItem is Objective o) {
			var viewer = new ObjectiveReader(o) { Owner = this };
			viewer.ShowDialog();
		} else if (_kind == ArchiveKind.Situations) {
			await RestoreSelectedAsync();
		}
	}

	private async Task RestoreSelectedAsync() {
		if (_restoreInProgress) return;

		var selected = ArchiveList.SelectedItem;
		Action<bool>? setArchived = selected switch {
			Objective { IsArchived: true } objective => archived => objective.IsArchived = archived,
			Situation { IsArchived: true } situation => archived => situation.IsArchived = archived,
			_ => null
		};
		if (setArchived is null) return;

		_restoreInProgress = true;
		IsEnabled = false;
		try {
			setArchived(false);
			await SessionManager.SaveCurrentProfileAsync();
		} catch (Exception ex) {
			setArchived(true);
			_view.Refresh();
			ArchiveList.SelectedItem = selected;
			MessageBox.Show(this, $"Failed to save data:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		} finally {
			_restoreInProgress = false;
			IsEnabled = true;
		}

		_view.Refresh();
	}

	protected override void OnClosing(CancelEventArgs e) {
		base.OnClosing(e);
		if (_restoreInProgress) {
			e.Cancel = true;
		}
	}

	private void ArchiveList_SelectionChanged(object sender, SelectionChangedEventArgs e) {
		RestoreButton.IsEnabled = ArchiveList.SelectedItem != null;
	}
}
