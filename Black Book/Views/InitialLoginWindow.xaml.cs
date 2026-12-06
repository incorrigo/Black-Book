using BlackBook.Storage;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BlackBook.Views;

public partial class InitialLoginWindow : Window {
	public ObservableCollection<ProfileItem> Profiles { get; set; } = new();
	private CollectionViewSource profileViewSource;

	public InitialLoginWindow () {
		InitializeComponent();
		Closed += (_, _) => PasswordInput.Clear();
		LoadProfiles();
		ProfileList.ItemsSource = Profiles;
	}

	private void LoadProfiles () {
		Profiles.Clear();
		var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Users");
		if (!Directory.Exists(root)) return;

		foreach (var dir in Directory.GetDirectories(root)) {
			var profileName = Path.GetFileName(dir);
			try {
				profileName = ProfilePaths.ValidateProfileName(profileName);
			}
			catch (ArgumentException) {
				continue;
			}

			var hasData = File.Exists(Path.Combine(dir, "file"));
			var hasKey = File.Exists(Path.Combine(dir, "file.file"));

			Profiles.Add(new ProfileItem {
				Name = profileName,
				HasData = hasData,
				HasKey = hasKey,
				DotColor = GetDotBrush(hasData, hasKey),
				NameBrush = GetNameBrush(hasData, hasKey)
			});
		}

		// Explicitly reset ItemsSource to refresh ListView
		ProfileList.ItemsSource = null;
		ProfileList.ItemsSource = Profiles;
	}

	private void CreateProfile_Click (object sender, RoutedEventArgs e) {
		var setup = new CertificateSetupWindow(onProfileCreated: LoadProfiles) { Owner = this };
		if (setup.ShowDialog() == true) {
			if (Profiles.Count > 0) {
				ProfileList.SelectedIndex = Profiles.Count - 1;
				PasswordInput.Clear();
				PasswordInput.Focus();
			}
		}
	}



	private void Cancel_Click (object sender, RoutedEventArgs e) => Close();

	private void ProfileList_SelectionChanged (object sender, SelectionChangedEventArgs e) {
		PasswordInput.Clear();
		FocusSelectedProfilePassword();
	}

	private void ProfileList_PreviewMouseLeftButtonUp (object sender, MouseButtonEventArgs e) {
		if (e.OriginalSource is DependencyObject source &&
			ItemsControl.ContainerFromElement(ProfileList, source) is ListViewItem { IsSelected: true }) {
			FocusSelectedProfilePassword();
		}
	}

	private void FocusSelectedProfilePassword () {
		if (ProfileList.SelectedItem is not ProfileItem selectedProfile) return;

		Dispatcher.BeginInvoke(new Action(() => {
			if (ProfileList.SelectedItem == selectedProfile) {
				PasswordInput.Focus();
			}
		}), DispatcherPriority.Input);
	}



	private async void Unlock_Click (object sender, RoutedEventArgs e) {
		if (ProfileList.SelectedItem is not ProfileItem selectedProfile) {
			MessageBox.Show("Please select a profile first.", "Incomplete",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}

		if (!selectedProfile.HasData) {
			MessageBox.Show("Selected profile is missing its data file.", "Error",
				MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}

		if (!selectedProfile.HasKey) {
			MessageBox.Show("This profile is locked because file.file is not present.\r\n\r\nReplace file.file in the profile folder to unlock it.",
				"Black Book | Key Removed",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}

		var password = PasswordInput.Password;
		if (string.IsNullOrWhiteSpace(password)) {
			MessageBox.Show("Enter a password.", "Incomplete",
				MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}

		bool ok;
		try {
			using var submission = PendingSubmission.TryBegin(this);
			if (submission is null) return;
			ok = await SessionManager.LoadSessionAsync(selectedProfile.Name, password);
		}
		catch (Exception ex) {
			MessageBox.Show($"Could not open profile: {ex.Message}", "Error",
				MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}

		if (!ok) {
			MessageBox.Show("Incorrect password.", "Error",
				MessageBoxButton.OK, MessageBoxImage.Error);
			return;
		}

		new MainWindow().Show();
		Close();
	}

	private static Brush GetDotBrush (bool hasData, bool hasKey) {
		if (hasData && hasKey) return Brushes.Blue;
		if (hasData) return Brushes.DarkGoldenrod;
		return Brushes.Gray;
	}

	private static Brush GetNameBrush (bool hasData, bool hasKey) {
		if (hasData && hasKey) return Brushes.Black;
		if (hasData) return Brushes.DarkGoldenrod;
		return Brushes.Gray;
	}
}

public class ProfileItem {
	public string Name { get; set; } = string.Empty;
	public bool HasData { get; set; }
	public bool HasKey { get; set; }
	public Brush DotColor { get; set; } = Brushes.Gray;
	public Brush NameBrush { get; set; } = Brushes.Black;
}
