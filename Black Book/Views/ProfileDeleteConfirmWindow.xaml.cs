// ProfileDeleteConfirmWindow.xaml.cs
using System.Windows;

namespace BlackBook.Views;

public partial class ProfileDeleteConfirmWindow : Window {
	public string ProfileName => ProfileNameBox.Text.Trim();
	public string ConfirmDelete => ConfirmDeleteBox.Text.Trim();

	public ProfileDeleteConfirmWindow () {
		InitializeComponent();
	}

	internal (string ProfileName, string Password, string ConfirmDelete)? ShowConfirmation () {
		try {
			if (ShowDialog() != true) return null;
			return (ProfileName, PasswordBox.Password, ConfirmDelete);
		}
		finally {
			PasswordBox.Clear();
			ProfileNameBox.IsUndoEnabled = false;
			ProfileNameBox.Clear();
			ConfirmDeleteBox.IsUndoEnabled = false;
			ConfirmDeleteBox.Clear();
		}
	}

	private void Cancel_Click (object sender, RoutedEventArgs e) {
		DialogResult = false;
	}

	private void Delete_Click (object sender, RoutedEventArgs e) {
		using var password = PasswordBox.SecurePassword;
		if (string.IsNullOrEmpty(ProfileName) || password.Length == 0 || ConfirmDelete != "DELETE") {
			MessageBox.Show("You must type your profile name, password, and DELETE", "Delete Confirmation", MessageBoxButton.OK, MessageBoxImage.Warning);
			return;
		}
		DialogResult = true;
	}
}
