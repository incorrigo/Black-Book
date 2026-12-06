// CertificateSetupWindow.xaml.cs
using BlackBook.Security;
using BlackBook.Storage;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace BlackBook.Views {
	public partial class CertificateSetupWindow : Window {
		private readonly Action? _onProfileCreated;

		public CertificateSetupWindow (Action? onProfileCreated = null) {
			InitializeComponent();
			CreateButton.IsEnabled = false;
			_onProfileCreated = onProfileCreated;
			Closed += (_, _) => {
				PasswordBox.PasswordChanged -= PasswordChanged;
				ConfirmPasswordBox.PasswordChanged -= PasswordChanged;
				UserNameBox.TextChanged -= UserNameBox_TextChanged;
				PasswordBox.Clear();
				ConfirmPasswordBox.Clear();
				UserNameBox.IsUndoEnabled = false;
				UserNameBox.Clear();
				InitialsMarker.Text = string.Empty;
			};
		}

		private async void CreateKey_Click (object sender, RoutedEventArgs e) {
			var name = UserNameBox.Text.Trim();
			var password = PasswordBox.Password;

			if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(password)) {
				MessageBox.Show("Name and password cannot be empty.", "Incomplete",
					MessageBoxButton.OK, MessageBoxImage.Warning);
				return;
			}
			if (!PasswordCharacters.Matches(ConfirmPasswordBox, password)) {
				MessageBox.Show("Passwords do not match. Please confirm the password.", "Incomplete",
					MessageBoxButton.OK, MessageBoxImage.Warning);
				return;
			}

			try {
				using var submission = PendingSubmission.TryBegin(this);
				if (submission is null) return;
				await SecureProfileManager.CreateProfileAsync(
					userName: name,
					password: password,
					initialData: new BlackBookContainer(),
					usersRootDirectory: Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Users"),
					ct: CancellationToken.None
				);
			}
			catch (ProfileAlreadyExistsException ex) {
				MessageBox.Show(ex.Message, "Profile name in use", MessageBoxButton.OK, MessageBoxImage.Warning);
				UserNameBox.Focus();
				UserNameBox.SelectAll();
				return;
			}
			catch (Exception ex) {
				MessageBox.Show($"Failed to initialize profile data:\n{ex.Message}",
					"Error", MessageBoxButton.OK, MessageBoxImage.Error);
				return;
			}

			MessageBox.Show("Profile created successfully.", "Success",
				MessageBoxButton.OK, MessageBoxImage.Information);

			// Explicitly invoke callback to reload profiles after creation
			_onProfileCreated?.Invoke();

			DialogResult = true;
			Close();
		}


		private void Cancel_Click (object sender, RoutedEventArgs e) {
			this.Close();
		}

		private void UserNameBox_TextChanged (object sender, System.Windows.Controls.TextChangedEventArgs e) {
			// Update initials marker (first letters of each word in name, uppercase)
			var initials = new string(UserNameBox.Text
				.Split(' ', StringSplitOptions.RemoveEmptyEntries)
				.Select(word => word[0])
				.ToArray()).ToUpper();
			InitialsMarker.Text = initials;
			ValidateForm();
		}

		private void PasswordChanged (object sender, RoutedEventArgs e) => ValidateForm();

		private void ValidateForm () {
			using var password = new PasswordCharacters(PasswordBox);
			using var confirm = new PasswordCharacters(ConfirmPasswordBox);
			PasswordStrengthIndicator.Fill = password.Strength() switch {
				PasswordStrength.Weak => new SolidColorBrush(Color.FromRgb(120, 40, 40)),   // dark red
				PasswordStrength.Medium => new SolidColorBrush(Color.FromRgb(128, 0, 128)),   // purple
				PasswordStrength.Strong => new SolidColorBrush(Color.FromRgb(255, 20, 147)), // deep pink
				_ => new SolidColorBrush(Color.FromRgb(128, 128, 128)) // gray for none
			};
			bool matches = !password.Value.IsEmpty && password.Value.SequenceEqual(confirm.Value);
			ConfirmPasswordBox.BorderBrush = matches
				? new SolidColorBrush(Color.FromRgb(0, 200, 0))       // green when matching
				: new SolidColorBrush(Color.FromRgb(171, 173, 179));  // light gray default
			CreateButton.IsEnabled = !string.IsNullOrWhiteSpace(UserNameBox.Text) && !password.Value.IsWhiteSpace() && matches;
		}
	}
}
